using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ReunionNotesWin.Services;

public record AudioDeviceInfo(string Id, string Name, bool IsDefault);

public sealed class DualAudioRecorder : IDisposable
{
    private const int TargetSampleRate = 16000;
    private static readonly WaveFormat TargetPcmFormat = new(TargetSampleRate, 16, 1);

    private WasapiCapture? _micCapture;
    private WasapiLoopbackCapture? _loopbackCapture;

    private WaveFileWriter? _micWriter;
    private WaveFileWriter? _systemWriter;

    private BufferedWaveProvider? _micBuffer;
    private IWaveProvider? _micResampled16;

    private BufferedWaveProvider? _systemBuffer;
    private IWaveProvider? _systemResampled16;

    private readonly Stopwatch _stopwatch = new();
    private readonly object _micLock = new();
    private readonly object _systemLock = new();

    private long _micSamplesWritten;
    private long _systemSamplesWritten;
    private bool _isRecording;

    public bool IsRecording => _isRecording;
    public bool IsMicMuted { get; set; }
    public bool IsSystemMuted { get; set; }

    public string? CurrentMicPath { get; private set; }
    public string? CurrentSystemPath { get; private set; }
    public TimeSpan Elapsed => _stopwatch.Elapsed;

    public event Action<float>? MicLevelChanged;
    public event Action<float>? SystemLevelChanged;
    public event Action<string>? RecordingError;

    public static List<AudioDeviceInfo> GetCaptureDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        try
        {
            defaultId = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications).ID;
        }
        catch { }

        return enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Select(d => new AudioDeviceInfo(d.ID, d.FriendlyName, d.ID == defaultId))
            .ToList();
    }

    public static List<AudioDeviceInfo> GetRenderDevices()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        try
        {
            defaultId = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
        }
        catch { }

        return enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(d => new AudioDeviceInfo(d.ID, d.FriendlyName, d.ID == defaultId))
            .ToList();
    }

    public void Start(string outputFolder, string noteId, string? micDeviceId = null, string? renderDeviceId = null)
    {
        if (_isRecording) return;

        Directory.CreateDirectory(outputFolder);
        CurrentMicPath = Path.Combine(outputFolder, $"{noteId}_mic.wav");
        CurrentSystemPath = Path.Combine(outputFolder, $"{noteId}_sys.wav");

        _micSamplesWritten = 0;
        _systemSamplesWritten = 0;

        using var enumerator = new MMDeviceEnumerator();

        // 1. Configurar captura de Micrófono
        MMDevice? micDevice = null;
        try
        {
            micDevice = !string.IsNullOrWhiteSpace(micDeviceId)
                ? enumerator.GetDevice(micDeviceId)
                : enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
        }
        catch
        {
            try { micDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia); } catch { }
        }

        if (micDevice != null)
        {
            _micCapture = new WasapiCapture(micDevice);
            (_micBuffer, _micResampled16) = CreateResamplerPipeline(_micCapture.WaveFormat);
            _micWriter = new WaveFileWriter(CurrentMicPath, TargetPcmFormat);
            _micCapture.DataAvailable += OnMicDataAvailable;
            _micCapture.RecordingStopped += OnCaptureStopped;
        }

        // 2. Configurar captura de Audio Interno (WASAPI Loopback)
        MMDevice? renderDevice = null;
        try
        {
            renderDevice = !string.IsNullOrWhiteSpace(renderDeviceId)
                ? enumerator.GetDevice(renderDeviceId)
                : enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        }
        catch { }

        if (renderDevice != null)
        {
            _loopbackCapture = new WasapiLoopbackCapture(renderDevice);
            (_systemBuffer, _systemResampled16) = CreateResamplerPipeline(_loopbackCapture.WaveFormat);
            _systemWriter = new WaveFileWriter(CurrentSystemPath, TargetPcmFormat);
            _loopbackCapture.DataAvailable += OnSystemDataAvailable;
            _loopbackCapture.RecordingStopped += OnCaptureStopped;
        }

        if (_micCapture == null && _loopbackCapture == null)
        {
            throw new InvalidOperationException("No se encontró ningún dispositivo de micrófono ni de salida de audio activo.");
        }

        _isRecording = true;
        _stopwatch.Restart();

        _micCapture?.StartRecording();
        _loopbackCapture?.StartRecording();
    }

    private static (BufferedWaveProvider Buffer, IWaveProvider Output16kMono) CreateResamplerPipeline(WaveFormat sourceFormat)
    {
        var buffer = new BufferedWaveProvider(sourceFormat)
        {
            DiscardOnBufferOverflow = true,
            ReadFully = false
        };

        ISampleProvider sampleProvider = buffer.ToSampleProvider();

        if (sourceFormat.Channels > 1)
        {
            sampleProvider = new MultiChannelToMonoSampleProvider(sampleProvider);
        }

        if (sampleProvider.WaveFormat.SampleRate != TargetSampleRate)
        {
            sampleProvider = new WdlResamplingSampleProvider(sampleProvider, TargetSampleRate);
        }

        var pcm16 = new SampleToWaveProvider16(sampleProvider);
        return (buffer, pcm16);
    }

    private void OnMicDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_isRecording || e.BytesRecorded == 0 || _micCapture == null) return;

        float peak = IsMicMuted ? 0f : CalculatePeak(e.Buffer, e.BytesRecorded, _micCapture.WaveFormat);
        MicLevelChanged?.Invoke(peak);

        lock (_micLock)
        {
            WriteSynchronizedAudio(
                _micBuffer,
                _micResampled16,
                _micWriter,
                e.Buffer,
                e.BytesRecorded,
                IsMicMuted,
                ref _micSamplesWritten);
        }
    }

    private void OnSystemDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_isRecording || e.BytesRecorded == 0 || _loopbackCapture == null) return;

        float peak = IsSystemMuted ? 0f : CalculatePeak(e.Buffer, e.BytesRecorded, _loopbackCapture.WaveFormat);
        SystemLevelChanged?.Invoke(peak);

        lock (_systemLock)
        {
            WriteSynchronizedAudio(
                _systemBuffer,
                _systemResampled16,
                _systemWriter,
                e.Buffer,
                e.BytesRecorded,
                IsSystemMuted,
                ref _systemSamplesWritten);
        }
    }

    private void WriteSynchronizedAudio(
        BufferedWaveProvider? buffer,
        IWaveProvider? resampled16,
        WaveFileWriter? writer,
        byte[] rawData,
        int bytesRecorded,
        bool isMuted,
        ref long samplesWritten)
    {
        if (buffer == null || resampled16 == null || writer == null) return;

        // Rellenar silencio si hubo pausa de paquetes (común en WASAPI Loopback cuando no suena nada)
        long expectedSamples = (long)(_stopwatch.Elapsed.TotalSeconds * TargetSampleRate);
        long gapSamples = expectedSamples - samplesWritten;
        if (gapSamples > TargetSampleRate / 10) // > 100ms de brecha
        {
            // Estimamos la duración del bloque actual para no adelantarnos
            long currentChunkEstimate = (long)((double)bytesRecorded / buffer.WaveFormat.AverageBytesPerSecond * TargetSampleRate);
            long silenceToWrite = Math.Max(0, gapSamples - currentChunkEstimate);
            if (silenceToWrite > 0)
            {
                WriteSilence(writer, silenceToWrite);
                samplesWritten += silenceToWrite;
            }
        }

        buffer.AddSamples(rawData, 0, bytesRecorded);

        byte[] outBuf = new byte[4096];
        int read;
        while ((read = resampled16.Read(outBuf, 0, outBuf.Length)) > 0)
        {
            if (isMuted)
            {
                Array.Clear(outBuf, 0, read);
            }
            writer.Write(outBuf, 0, read);
            samplesWritten += read / 2; // 16-bit mono = 2 bytes por muestra
        }
    }

    private static void WriteSilence(WaveFileWriter writer, long sampleCount)
    {
        const int chunkSamples = 4096;
        byte[] zeros = new byte[chunkSamples * 2];
        long remaining = sampleCount;
        while (remaining > 0)
        {
            int toWrite = (int)Math.Min(remaining, chunkSamples);
            writer.Write(zeros, 0, toWrite * 2);
            remaining -= toWrite;
        }
    }

    private static float CalculatePeak(byte[] buffer, int bytesRecorded, WaveFormat format)
    {
        float max = 0f;
        if (format.Encoding == WaveFormatEncoding.IeeeFloat)
        {
            for (int i = 0; i + 3 < bytesRecorded; i += 4)
            {
                float sample = Math.Abs(BitConverter.ToSingle(buffer, i));
                if (sample > max) max = sample;
            }
        }
        else if (format.BitsPerSample == 16)
        {
            for (int i = 0; i + 1 < bytesRecorded; i += 2)
            {
                float sample = Math.Abs(BitConverter.ToInt16(buffer, i) / 32768f);
                if (sample > max) max = sample;
            }
        }
        return Math.Clamp(max, 0f, 1f);
    }

    private void OnCaptureStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception != null)
        {
            RecordingError?.Invoke(e.Exception.Message);
        }
    }

    public async Task<TimeSpan> StopAsync()
    {
        if (!_isRecording) return TimeSpan.Zero;

        _isRecording = false;
        _stopwatch.Stop();
        var duration = _stopwatch.Elapsed;

        try { _micCapture?.StopRecording(); } catch { }
        try { _loopbackCapture?.StopRecording(); } catch { }

        await Task.Delay(150);

        CleanupStreams();
        MicLevelChanged?.Invoke(0f);
        SystemLevelChanged?.Invoke(0f);

        return duration;
    }

    private void CleanupStreams()
    {
        lock (_micLock)
        {
            _micCapture?.Dispose();
            _micCapture = null;
            _micWriter?.Dispose();
            _micWriter = null;
            _micBuffer = null;
            _micResampled16 = null;
        }

        lock (_systemLock)
        {
            _loopbackCapture?.Dispose();
            _loopbackCapture = null;
            _systemWriter?.Dispose();
            _systemWriter = null;
            _systemBuffer = null;
            _systemResampled16 = null;
        }
    }

    public void Dispose()
    {
        if (_isRecording)
        {
            _isRecording = false;
            try { _micCapture?.StopRecording(); } catch { }
            try { _loopbackCapture?.StopRecording(); } catch { }
        }
        CleanupStreams();
    }

    private sealed class MultiChannelToMonoSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly int _channels;
        private float[] _sourceBuffer = Array.Empty<float>();

        public WaveFormat WaveFormat { get; }

        public MultiChannelToMonoSampleProvider(ISampleProvider source)
        {
            _source = source;
            _channels = source.WaveFormat.Channels;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int sourceNeeded = count * _channels;
            if (_sourceBuffer.Length < sourceNeeded)
            {
                _sourceBuffer = new float[sourceNeeded];
            }

            int sourceRead = _source.Read(_sourceBuffer, 0, sourceNeeded);
            int framesRead = sourceRead / _channels;

            for (int i = 0; i < framesRead; i++)
            {
                float sum = 0f;
                int baseIdx = i * _channels;
                for (int ch = 0; ch < _channels; ch++)
                {
                    sum += _sourceBuffer[baseIdx + ch];
                }
                buffer[offset + i] = sum / _channels;
            }

            return framesRead;
        }
    }
}
