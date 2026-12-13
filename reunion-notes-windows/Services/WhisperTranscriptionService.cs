using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ReunionNotesWin.Models;
using Whisper.net;
using Whisper.net.Ggml;
using Whisper.net.LibraryLoader;

namespace ReunionNotesWin.Services;

public sealed class WhisperTranscriptionService
{
    public static string GetModelFileName(WhisperModelSize size) => size switch
    {
        WhisperModelSize.Tiny => "ggml-tiny.bin",
        WhisperModelSize.Base => "ggml-base.bin",
        WhisperModelSize.Small => "ggml-small.bin",
        WhisperModelSize.Medium => "ggml-medium.bin",
        WhisperModelSize.LargeV3Turbo => "ggml-large-v3-turbo.bin",
        _ => "ggml-small.bin"
    };

    private static GgmlType ToGgmlType(WhisperModelSize size) => size switch
    {
        WhisperModelSize.Tiny => GgmlType.Tiny,
        WhisperModelSize.Base => GgmlType.Base,
        WhisperModelSize.Small => GgmlType.Small,
        WhisperModelSize.Medium => GgmlType.Medium,
        WhisperModelSize.LargeV3Turbo => GgmlType.LargeV3Turbo,
        _ => GgmlType.Small
    };

    public static string GetModelPath(AppSettings settings)
    {
        string modelsDir = Path.Combine(settings.DataDirectory, "models");
        return Path.Combine(modelsDir, GetModelFileName(settings.WhisperModel));
    }

    public static bool IsModelDownloaded(AppSettings settings) => File.Exists(GetModelPath(settings));

    public async Task<string> EnsureModelDownloadedAsync(
        AppSettings settings,
        IProgress<string>? statusProgress = null,
        CancellationToken ct = default)
    {
        string modelPath = GetModelPath(settings);
        if (File.Exists(modelPath))
            return modelPath;

        Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
        string tempPath = modelPath + ".downloading";
        if (File.Exists(tempPath)) File.Delete(tempPath);

        statusProgress?.Report($"Descargando modelo Whisper ({settings.WhisperModel})...");

        await using (var modelStream = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(
            ToGgmlType(settings.WhisperModel),
            QuantizationType.NoQuantization,
            ct))
        await using (var fileWriter = File.Create(tempPath))
        {
            byte[] buffer = new byte[81920];
            long totalBytes = 0;
            int read;
            DateTime lastReport = DateTime.UtcNow;

            while ((read = await modelStream.ReadAsync(buffer, ct)) > 0)
            {
                await fileWriter.WriteAsync(buffer.AsMemory(0, read), ct);
                totalBytes += read;
                if ((DateTime.UtcNow - lastReport).TotalMilliseconds > 400)
                {
                    double mb = totalBytes / (1024.0 * 1024.0);
                    statusProgress?.Report($"Descargando modelo {settings.WhisperModel}: {mb:F1} MB...");
                    lastReport = DateTime.UtcNow;
                }
            }
        }

        File.Move(tempPath, modelPath, overwrite: true);
        statusProgress?.Report($"Modelo {settings.WhisperModel} descargado.");
        return modelPath;
    }

    public async Task<(List<TranscriptSegment> Segments, string BackendUsed)> TranscribeDualTrackAsync(
        string? micWavPath,
        string? systemWavPath,
        AppSettings settings,
        IProgress<string>? statusProgress = null,
        CancellationToken ct = default)
    {
        string modelPath = await EnsureModelDownloadedAsync(settings, statusProgress, ct);

        ConfigureLibraryOrder(settings.GpuBackend);

        statusProgress?.Report("Cargando modelo Whisper en GPU/CPU...");

        using var factory = WhisperFactory.FromPath(modelPath);
        string backendUsed = RuntimeOptions.LoadedLibrary?.ToString() ?? "Desconocido";

        var builder = factory.CreateBuilder();
        if (!string.IsNullOrWhiteSpace(settings.Language) &&
            !settings.Language.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            builder.WithLanguage(settings.Language);
        }
        else
        {
            builder.WithLanguageDetection();
        }

        await using var processor = builder.Build();
        var allSegments = new List<TranscriptSegment>();

        if (!string.IsNullOrWhiteSpace(micWavPath) && HasAudibleSignal(micWavPath))
        {
            statusProgress?.Report($"Transcribiendo Micrófono ({backendUsed})...");
            var micSegments = await TranscribeSingleFileAsync(processor, micWavPath, "Tú (Mic)", true, ct);
            allSegments.AddRange(micSegments);
        }

        if (!string.IsNullOrWhiteSpace(systemWavPath) && HasAudibleSignal(systemWavPath))
        {
            statusProgress?.Report($"Transcribiendo Audio PC ({backendUsed})...");
            var sysSegments = await TranscribeSingleFileAsync(processor, systemWavPath, "Remoto (PC)", false, ct);

            if (settings.EnableSpeakerDiarization && sysSegments.Count > 0)
            {
                var diarizer = new SpeakerDiarizationService();
                await diarizer.DiarizeRemoteSegmentsAsync(systemWavPath, sysSegments, settings, statusProgress, ct);
            }

            allSegments.AddRange(sysSegments);
        }

        var ordered = allSegments
            .OrderBy(s => s.Start)
            .ThenBy(s => s.End)
            .ToList();

        return (ordered, backendUsed);
    }

    private static async Task<List<TranscriptSegment>> TranscribeSingleFileAsync(
        WhisperProcessor processor,
        string wavPath,
        string speaker,
        bool isLocalUser,
        CancellationToken ct)
    {
        var results = new List<TranscriptSegment>();
        await using var fileStream = File.OpenRead(wavPath);

        await foreach (var segment in processor.ProcessAsync(fileStream, ct))
        {
            string text = segment.Text.Trim();
            if (string.IsNullOrWhiteSpace(text)) continue;

            // Filtrar artefactos comunes de Whisper en silencio
            if (text.Equals("[BLANK_AUDIO]", StringComparison.OrdinalIgnoreCase) ||
                text.Equals("[Música]", StringComparison.OrdinalIgnoreCase) && (segment.End - segment.Start) < TimeSpan.FromSeconds(1))
            {
                continue;
            }

            results.Add(new TranscriptSegment
            {
                Start = segment.Start,
                End = segment.End,
                Speaker = speaker,
                IsLocalUser = isLocalUser,
                Text = text
            });
        }

        return results;
    }

    private static void ConfigureLibraryOrder(GpuBackendPreference preference)
    {
        if (RuntimeOptions.LoadedLibrary != null) return;

        RuntimeOptions.RuntimeLibraryOrder = preference switch
        {
            GpuBackendPreference.Cuda => new List<RuntimeLibrary>
            {
                RuntimeLibrary.Cuda, RuntimeLibrary.Cuda12, RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu
            },
            GpuBackendPreference.Vulkan => new List<RuntimeLibrary>
            {
                RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu
            },
            GpuBackendPreference.Cpu => new List<RuntimeLibrary>
            {
                RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx
            },
            _ => new List<RuntimeLibrary>
            {
                RuntimeLibrary.Cuda, RuntimeLibrary.Cuda12, RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx
            }
        };
    }

    private static bool HasAudibleSignal(string wavPath)
    {
        if (!File.Exists(wavPath)) return false;
        var info = new FileInfo(wavPath);
        if (info.Length <= 44 + 3200) return false; // Menos de ~0.1s a 16kHz 16-bit mono

        using var fs = File.OpenRead(wavPath);
        fs.Seek(44, SeekOrigin.Begin); // Saltar cabecera WAV estándar
        byte[] buffer = new byte[8192];
        int read;
        short maxSample = 0;

        while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (int i = 0; i + 1 < read; i += 2)
            {
                short sample = BitConverter.ToInt16(buffer, i);
                short abs = sample == short.MinValue ? short.MaxValue : Math.Abs(sample);
                if (abs > maxSample) maxSample = abs;
                if (maxSample > 200) return true; // Señal audible detectada
            }
        }
        return false;
    }
}
