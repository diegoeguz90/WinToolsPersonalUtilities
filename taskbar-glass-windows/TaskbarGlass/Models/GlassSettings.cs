using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskbarGlass.Models;

public enum GlassStyle
{
    Acrylic = 0,
    Blur = 1,
    Clear = 2
}

public enum TintMode
{
    Auto = 0,
    Dark = 1,
    Light = 2
}

public enum WindowBackdropMode
{
    Off = 0,
    Mica = 1,
    Acrylic = 2,
    MicaAlt = 3
}

public sealed class GlassSettings
{
    public GlassStyle Style { get; set; } = GlassStyle.Acrylic;
    public int OpacityPercent { get; set; } = 20;
    public TintMode Tint { get; set; } = TintMode.Auto;
    public bool Enabled { get; set; } = true;
    public int RefreshIntervalMs { get; set; } = 150;
    public WindowBackdropMode WindowBackdrop { get; set; } = WindowBackdropMode.Off;
    public int DesktopIconsOpacityPercent { get; set; } = 100;

    public GlassSettings Clone() => new()
    {
        Style = Style,
        OpacityPercent = Math.Clamp(OpacityPercent, 0, 100),
        Tint = Tint,
        Enabled = Enabled,
        RefreshIntervalMs = Math.Clamp(RefreshIntervalMs, 50, 2000),
        WindowBackdrop = WindowBackdrop,
        DesktopIconsOpacityPercent = Math.Clamp(DesktopIconsOpacityPercent, 50, 100)
    };
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TaskbarGlass",
        "settings.json");

    public static GlassSettings Load(string? path = null)
    {
        var filePath = path ?? DefaultPath;
        try
        {
            if (!File.Exists(filePath))
            {
                return new GlassSettings();
            }

            var json = File.ReadAllText(filePath);
            var loaded = JsonSerializer.Deserialize<GlassSettings>(json, JsonOptions);
            return loaded?.Clone() ?? new GlassSettings();
        }
        catch
        {
            return new GlassSettings();
        }
    }

    public static void Save(GlassSettings settings, string? path = null)
    {
        var filePath = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(settings.Clone(), JsonOptions);
        File.WriteAllText(filePath, json);
    }
}
