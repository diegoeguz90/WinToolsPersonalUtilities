using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using ReunionNotesWin.Models;

namespace ReunionNotesWin.Services;

public sealed class NotesRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static string DefaultSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ReunionNotesWin",
        "settings.json");

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(DefaultSettingsPath))
            {
                string json = File.ReadAllText(DefaultSettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded != null) return loaded;
            }
        }
        catch { }

        return new AppSettings();
    }

    public void SaveSettings(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DefaultSettingsPath)!);
        Directory.CreateDirectory(settings.DataDirectory);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(DefaultSettingsPath, json);
    }

    public string GetNotesFolder(AppSettings settings)
    {
        string folder = Path.Combine(settings.DataDirectory, "notes");
        Directory.CreateDirectory(folder);
        return folder;
    }

    public string GetAudioFolder(AppSettings settings)
    {
        string folder = Path.Combine(settings.DataDirectory, "audio");
        Directory.CreateDirectory(folder);
        return folder;
    }

    public List<RecordingNote> LoadAllNotes(AppSettings settings)
    {
        string folder = GetNotesFolder(settings);
        var notes = new List<RecordingNote>();

        foreach (string file in Directory.EnumerateFiles(folder, "*.json"))
        {
            try
            {
                string json = File.ReadAllText(file);
                var note = JsonSerializer.Deserialize<RecordingNote>(json, JsonOptions);
                if (note != null) notes.Add(note);
            }
            catch { }
        }

        return notes.OrderByDescending(n => n.CreatedAt).ToList();
    }

    public void SaveNote(RecordingNote note, AppSettings settings)
    {
        string folder = GetNotesFolder(settings);
        string path = Path.Combine(folder, $"{note.Id}.json");
        string json = JsonSerializer.Serialize(note, JsonOptions);
        File.WriteAllText(path, json);
    }

    public void DeleteNote(RecordingNote note, AppSettings settings)
    {
        string notePath = Path.Combine(GetNotesFolder(settings), $"{note.Id}.json");
        if (File.Exists(notePath)) File.Delete(notePath);
        DeleteAudioFiles(note);
    }

    public void DiscardNoteAudio(RecordingNote note, AppSettings settings)
    {
        DeleteAudioFiles(note);
        SaveNote(note, settings);
    }

    public void ApplyAudioRetentionPolicy(RecordingNote note, AppSettings settings)
    {
        switch (settings.AudioPolicy)
        {
            case AudioRetentionPolicy.DiscardAfterTranscription:
                DeleteAudioFiles(note);
                SaveNote(note, settings);
                break;

            case AudioRetentionPolicy.SaveMixedOnly:
                string mixPath = Path.Combine(GetAudioFolder(settings), $"{note.Id}_mix.wav");
                if (CreateMixedWav(note.MicAudioPath, note.SystemAudioPath, mixPath))
                {
                    SafeDelete(note.MicAudioPath);
                    SafeDelete(note.SystemAudioPath);
                    note.MicAudioPath = null;
                    note.SystemAudioPath = null;
                    note.MixedAudioPath = mixPath;
                    SaveNote(note, settings);
                }
                break;

            case AudioRetentionPolicy.KeepSeparateTracks:
            default:
                break;
        }
    }

    public bool ExportAudioTo(RecordingNote note, string destinationWavPath)
    {
        if (!string.IsNullOrWhiteSpace(note.MixedAudioPath) && File.Exists(note.MixedAudioPath))
        {
            File.Copy(note.MixedAudioPath, destinationWavPath, overwrite: true);
            return true;
        }

        return CreateMixedWav(note.MicAudioPath, note.SystemAudioPath, destinationWavPath);
    }

    private static bool CreateMixedWav(string? micPath, string? sysPath, string outputPath)
    {
        bool hasMic = !string.IsNullOrWhiteSpace(micPath) && File.Exists(micPath);
        bool hasSys = !string.IsNullOrWhiteSpace(sysPath) && File.Exists(sysPath);

        if (!hasMic && !hasSys) return false;

        if (hasMic && !hasSys)
        {
            File.Copy(micPath!, outputPath, overwrite: true);
            return true;
        }
        if (!hasMic && hasSys)
        {
            File.Copy(sysPath!, outputPath, overwrite: true);
            return true;
        }

        using var micReader = new WaveFileReader(micPath!);
        using var sysReader = new WaveFileReader(sysPath!);
        using var writer = new WaveFileWriter(outputPath, new WaveFormat(16000, 16, 1));

        byte[] micBuf = new byte[4096];
        byte[] sysBuf = new byte[4096];
        byte[] outBuf = new byte[4096];

        while (true)
        {
            int r1 = micReader.Read(micBuf, 0, micBuf.Length);
            int r2 = sysReader.Read(sysBuf, 0, sysBuf.Length);
            int maxBytes = Math.Max(r1, r2);
            if (maxBytes == 0) break;

            int samples = maxBytes / 2;
            for (int i = 0; i < samples; i++)
            {
                int byteIdx = i * 2;
                short s1 = byteIdx + 1 < r1 ? BitConverter.ToInt16(micBuf, byteIdx) : (short)0;
                short s2 = byteIdx + 1 < r2 ? BitConverter.ToInt16(sysBuf, byteIdx) : (short)0;
                int mixed = Math.Clamp(s1 + s2, short.MinValue, short.MaxValue);
                outBuf[byteIdx] = (byte)(mixed & 0xFF);
                outBuf[byteIdx + 1] = (byte)((mixed >> 8) & 0xFF);
            }

            writer.Write(outBuf, 0, samples * 2);
        }

        return true;
    }

    private static void DeleteAudioFiles(RecordingNote note)
    {
        SafeDelete(note.MicAudioPath);
        SafeDelete(note.SystemAudioPath);
        SafeDelete(note.MixedAudioPath);
        note.MicAudioPath = null;
        note.SystemAudioPath = null;
        note.MixedAudioPath = null;
    }

    private static void SafeDelete(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try { File.Delete(path); } catch { }
        }
    }

    public static string ExportToMarkdown(RecordingNote note)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {note.Title}");
        sb.AppendLine();
        sb.AppendLine($"- **Fecha:** {note.CreatedAt:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- **Duración:** {note.Duration:hh\\:mm\\:ss}");
        sb.AppendLine($"- **Estado:** {note.Status}");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(note.SummaryMarkdown))
        {
            sb.AppendLine($"## Resumen ({note.SummaryTemplate})");
            sb.AppendLine();
            sb.AppendLine(note.SummaryMarkdown);
            sb.AppendLine();
        }

        sb.AppendLine("## Transcripción");
        sb.AppendLine();
        foreach (var seg in note.Segments)
        {
            sb.AppendLine($"- **[{seg.Start:mm\\:ss}] {seg.Speaker}:** {seg.Text}");
        }

        return sb.ToString();
    }
}
