using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ReunionNotesWin.Models;
using SherpaOnnx;

namespace ReunionNotesWin.Services;

public sealed class SpeakerDiarizationService
{
    private const string ModelFileName = "wespeaker_en_voxceleb_resnet34.onnx";
    private const string ModelUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/speaker-recongition-models/wespeaker_en_voxceleb_resnet34.onnx";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static string GetModelPath(AppSettings settings)
    {
        return Path.Combine(settings.DataDirectory, "models", ModelFileName);
    }

    public async Task<string> EnsureModelDownloadedAsync(
        AppSettings settings,
        IProgress<string>? statusProgress = null,
        CancellationToken ct = default)
    {
        string modelPath = GetModelPath(settings);
        if (File.Exists(modelPath)) return modelPath;

        Directory.CreateDirectory(Path.GetDirectoryName(modelPath)!);
        string tempPath = modelPath + ".downloading";
        if (File.Exists(tempPath)) File.Delete(tempPath);

        statusProgress?.Report("Descargando modelo neuronal de voces (WeSpeaker)...");

        using var response = await Http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct))
        await using (var fileStream = File.Create(tempPath))
        {
            byte[] buffer = new byte[81920];
            long total = 0;
            int read;
            DateTime lastReport = DateTime.UtcNow;

            while ((read = await remoteStream.ReadAsync(buffer, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
                total += read;
                if ((DateTime.UtcNow - lastReport).TotalMilliseconds > 400)
                {
                    statusProgress?.Report($"Descargando modelo de voces: {total / (1024.0 * 1024.0):F1} MB...");
                    lastReport = DateTime.UtcNow;
                }
            }
        }

        File.Move(tempPath, modelPath, overwrite: true);
        return modelPath;
    }

    public async Task DiarizeRemoteSegmentsAsync(
        string systemWavPath,
        List<TranscriptSegment> segments,
        AppSettings settings,
        IProgress<string>? statusProgress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(systemWavPath) || !File.Exists(systemWavPath))
            return;

        var remoteSegments = segments.FindAll(s => !s.IsLocalUser);
        if (remoteSegments.Count == 0) return;

        string modelPath = await EnsureModelDownloadedAsync(settings, statusProgress, ct);
        statusProgress?.Report("Identificando voces remotas (Sherpa-ONNX)...");

        await Task.Run(() =>
        {
            using var extractor = CreateExtractorWithFallback(modelPath, settings.GpuBackend);
            using var manager = new SpeakerEmbeddingManager(extractor.Dim);

            int speakerCounter = 0;
            string lastSpeaker = "Remoto 1";

            using var fs = File.OpenRead(systemWavPath);
            long totalDataBytes = Math.Max(0, fs.Length - 44);

            foreach (var seg in remoteSegments)
            {
                ct.ThrowIfCancellationRequested();

                double durationSec = (seg.End - seg.Start).TotalSeconds;
                if (durationSec < 0.45)
                {
                    seg.Speaker = lastSpeaker;
                    continue;
                }

                float[]? samples = ReadPcm16MonoSegment(fs, totalDataBytes, seg.Start, seg.End);
                if (samples == null || samples.Length < 16000 * 0.4)
                {
                    seg.Speaker = lastSpeaker;
                    continue;
                }

                using var stream = extractor.CreateStream();
                stream.AcceptWaveform(16000, samples);
                stream.InputFinished();

                if (!extractor.IsReady(stream))
                {
                    seg.Speaker = lastSpeaker;
                    continue;
                }

                float[] embedding = extractor.Compute(stream);
                string matched = manager.Search(embedding, 0.50f);

                if (string.IsNullOrEmpty(matched))
                {
                    speakerCounter++;
                    string newSpeaker = $"Remoto {speakerCounter}";
                    manager.Add(newSpeaker, embedding);
                    seg.Speaker = newSpeaker;
                }
                else
                {
                    seg.Speaker = matched;
                }

                lastSpeaker = seg.Speaker;
            }
        }, ct);
    }

    private static SpeakerEmbeddingExtractor CreateExtractorWithFallback(string modelPath, GpuBackendPreference gpuPref)
    {
        if (gpuPref == GpuBackendPreference.Cuda || gpuPref == GpuBackendPreference.Auto)
        {
            try
            {
                var cudaConfig = new SpeakerEmbeddingExtractorConfig
                {
                    Model = modelPath,
                    NumThreads = 4,
                    Provider = "cuda",
                    Debug = 0
                };
                return new SpeakerEmbeddingExtractor(cudaConfig);
            }
            catch
            {
                // Fallback a CPU si ONNX CUDA provider no está disponible
            }
        }

        var cpuConfig = new SpeakerEmbeddingExtractorConfig
        {
            Model = modelPath,
            NumThreads = 4,
            Provider = "cpu",
            Debug = 0
        };
        return new SpeakerEmbeddingExtractor(cpuConfig);
    }

    private static float[]? ReadPcm16MonoSegment(FileStream fs, long totalDataBytes, TimeSpan start, TimeSpan end)
    {
        const int sampleRate = 16000;
        const int bytesPerSample = 2;

        long startSample = (long)(start.TotalSeconds * sampleRate);
        long endSample = (long)(end.TotalSeconds * sampleRate);
        if (endSample <= startSample) return null;

        // Limitar a máximo 12 segundos por segmento para el embedding (suficiente y rápido)
        long maxSamples = sampleRate * 12;
        if (endSample - startSample > maxSamples)
            endSample = startSample + maxSamples;

        long startByte = startSample * bytesPerSample;
        long byteCount = (endSample - startSample) * bytesPerSample;

        if (startByte >= totalDataBytes) return null;
        if (startByte + byteCount > totalDataBytes)
            byteCount = totalDataBytes - startByte;

        if (byteCount < bytesPerSample) return null;

        fs.Seek(44 + startByte, SeekOrigin.Begin);
        byte[] raw = new byte[byteCount];
        int read = fs.Read(raw, 0, raw.Length);
        int sampleCount = read / 2;

        float[] samples = new float[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            short s = BitConverter.ToInt16(raw, i * 2);
            samples[i] = s / 32768f;
        }
        return samples;
    }
}
