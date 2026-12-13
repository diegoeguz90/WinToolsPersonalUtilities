using System;
using System.IO;

namespace ReunionNotesWin.Models;

public enum GpuBackendPreference
{
    Cuda,
    Auto,
    Vulkan,
    Cpu
}

public enum AiProviderType
{
    LocalOllama,
    OpenAiCompatible,
    Gemini
}

public enum WhisperModelSize
{
    Tiny,
    Base,
    Small,
    Medium,
    LargeV3Turbo
}

public enum AudioRetentionPolicy
{
    KeepSeparateTracks,
    SaveMixedOnly,
    DiscardAfterTranscription
}

public class AppSettings
{
    public string? MicDeviceId { get; set; }
    public string? OutputDeviceId { get; set; }
    public WhisperModelSize WhisperModel { get; set; } = WhisperModelSize.Small;
    public string Language { get; set; } = "auto";
    public GpuBackendPreference GpuBackend { get; set; } = GpuBackendPreference.Cuda;
    public bool EnableSpeakerDiarization { get; set; } = true;
    public AudioRetentionPolicy AudioPolicy { get; set; } = AudioRetentionPolicy.KeepSeparateTracks;

    public AiProviderType AiProvider { get; set; } = AiProviderType.LocalOllama;
    public string AiEndpoint { get; set; } = "http://localhost:11434";
    public string AiModel { get; set; } = "llama3.2";
    public string AiApiKey { get; set; } = string.Empty;

    public bool AlwaysOnTop { get; set; } = true;
    public bool AutoTranscribeOnStop { get; set; } = true;
    public string DataDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ReunionNotesWin");
}
