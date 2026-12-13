using System.IO;
using System.Media;

namespace PomodoroGlass.App.Managers;

public sealed class SoundManager
{
    private const int SampleRate = 44100;

    public void PlayFocusStart(float volume, bool isMuted)
    {
        if (isMuted || volume <= 0.01f)
        {
            return;
        }

        // Warm ascending major triad (C5 -> E5 -> G5)
        byte[] wav = SynthesizeNotes(
        [
            (523.25, 0.00, 0.22, 0.35),
            (659.25, 0.09, 0.24, 0.35),
            (783.99, 0.18, 0.35, 0.40)
        ], volume);
        PlayWavBytes(wav);
    }

    public void PlayBreakBell(float volume, bool isMuted)
    {
        if (isMuted || volume <= 0.01f)
        {
            return;
        }

        // Gentle bell (F5 + A5)
        byte[] wav = SynthesizeNotes(
        [
            (698.46, 0.00, 0.45, 0.40),
            (880.00, 0.12, 0.50, 0.35)
        ], volume);
        PlayWavBytes(wav);
    }

    public void PlayTransition(float volume, bool isMuted)
    {
        if (isMuted || volume <= 0.01f)
        {
            return;
        }

        byte[] wav = SynthesizeNotes(
        [
            (587.33, 0.00, 0.18, 0.30),
            (880.00, 0.08, 0.28, 0.32)
        ], volume);
        PlayWavBytes(wav);
    }

    public void PlayTick(float volume, bool isMuted)
    {
        if (isMuted || volume <= 0.01f)
        {
            return;
        }

        byte[] wav = SynthesizeNotes(
        [
            (1100.0, 0.00, 0.025, 0.14)
        ], volume);
        PlayWavBytes(wav);
    }

    private static void PlayWavBytes(byte[] wavBytes)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using MemoryStream ms = new(wavBytes);
                using SoundPlayer player = new(ms);
                player.PlaySync();
            }
            catch
            {
                // Ignore audio playback errors on headless/muted systems.
            }
        });
    }

    private static byte[] SynthesizeNotes((double Freq, double StartSec, double DurationSec, double Gain)[] notes, float masterVolume)
    {
        double totalDuration = notes.Max(n => n.StartSec + n.DurationSec);
        int totalSamples = (int)(totalDuration * SampleRate);
        double[] buffer = new double[totalSamples];

        foreach ((double freq, double startSec, double durationSec, double gain) in notes)
        {
            int startSample = (int)(startSec * SampleRate);
            int noteSamples = (int)(durationSec * SampleRate);
            int attackSamples = Math.Max(1, (int)(0.012 * SampleRate));

            for (int i = 0; i < noteSamples; i++)
            {
                int idx = startSample + i;
                if (idx >= totalSamples)
                {
                    break;
                }

                double t = (double)i / SampleRate;
                double env = i < attackSamples
                    ? (double)i / attackSamples
                    : Math.Exp(-5.5 * (t / durationSec));

                // Fundamental + subtle second harmonic for warm glass-like tone
                double wave = Math.Sin(2.0 * Math.PI * freq * t) * 0.82
                            + Math.Sin(2.0 * Math.PI * freq * 2.0 * t) * 0.18;

                buffer[idx] += wave * env * gain * masterVolume;
            }
        }

        using MemoryStream ms = new();
        using BinaryWriter bw = new(ms);

        int dataSize = totalSamples * 2;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16); // PCM chunk size
        bw.Write((short)1); // PCM format
        bw.Write((short)1); // Mono
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2); // ByteRate
        bw.Write((short)2); // BlockAlign
        bw.Write((short)16); // BitsPerSample
        bw.Write("data"u8);
        bw.Write(dataSize);

        for (int i = 0; i < totalSamples; i++)
        {
            double clamped = Math.Clamp(buffer[i], -0.95, 0.95);
            bw.Write((short)(clamped * short.MaxValue));
        }

        bw.Flush();
        return ms.ToArray();
    }
}
