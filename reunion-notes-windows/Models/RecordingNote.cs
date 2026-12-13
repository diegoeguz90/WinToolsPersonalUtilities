using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;

namespace ReunionNotesWin.Models;

public class TranscriptSegment
{
    public TimeSpan Start { get; set; }
    public TimeSpan End { get; set; }
    public string Speaker { get; set; } = "Desconocido";
    public bool IsLocalUser { get; set; }
    public string Text { get; set; } = string.Empty;

    public string TimeRangeFormatted =>
        $"{Start:mm\\:ss} - {End:mm\\:ss}";
}

public class RecordingNote
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Title { get; set; } = "Nueva Grabación";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public TimeSpan Duration { get; set; }
    public string? MicAudioPath { get; set; }
    public string? SystemAudioPath { get; set; }
    public string? MixedAudioPath { get; set; }
    public List<TranscriptSegment> Segments { get; set; } = new();
    public string SummaryMarkdown { get; set; } = string.Empty;
    public string SummaryTemplate { get; set; } = "Reunión General";
    public string Status { get; set; } = "Grabado";

    [JsonIgnore]
    public bool HasAnyAudio =>
        (!string.IsNullOrWhiteSpace(MixedAudioPath) && File.Exists(MixedAudioPath)) ||
        (!string.IsNullOrWhiteSpace(MicAudioPath) && File.Exists(MicAudioPath)) ||
        (!string.IsNullOrWhiteSpace(SystemAudioPath) && File.Exists(SystemAudioPath));
}
