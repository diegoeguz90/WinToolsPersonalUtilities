namespace CleanWin.Core.Models;

/// <summary>
/// Categories supported by the Windows 11 diagnostic scanner.
/// </summary>
public enum ScanCategory
{
    UserCaches,
    AppData,
    SystemLogs,
    Downloads,
    InstalledApps,
    DevCaches,
    WindowsUpdate
}

public static class ScanCategoryExtensions
{
    public static string GetDisplayName(this ScanCategory category) => category switch
    {
        ScanCategory.UserCaches => "Cachés y Temporales",
        ScanCategory.AppData => "Datos de Aplicaciones (AppData)",
        ScanCategory.SystemLogs => "Registros y Volcados (Logs)",
        ScanCategory.Downloads => "Descargas (Downloads)",
        ScanCategory.InstalledApps => "Aplicaciones Instaladas",
        ScanCategory.DevCaches => "Cachés de Desarrollo",
        ScanCategory.WindowsUpdate => "Caché de Windows Update",
        _ => category.ToString()
    };

    public static string GetSubtitle(this ScanCategory category) => category switch
    {
        ScanCategory.UserCaches => @"%TEMP%, INetCache, CrashDumps, D3DSCache",
        ScanCategory.AppData => @"%APPDATA% y %LOCALAPPDATA%",
        ScanCategory.SystemLogs => @"WER, C:\Windows\Temp, CrashDumps",
        ScanCategory.Downloads => @"%USERPROFILE%\Downloads",
        ScanCategory.InstalledApps => @"Registro Uninstall y %LOCALAPPDATA%\Programs",
        ScanCategory.DevCaches => "pip, uv, npm, NuGet, Cargo, Gradle, Hugging Face, Docker",
        ScanCategory.WindowsUpdate => @"C:\Windows\SoftwareDistribution\Download & DeliveryOptimization",
        _ => string.Empty
    };

    /// <summary>
    /// Segoe Fluent Icons glyph codepoint for Windows 11 UI.
    /// </summary>
    public static string GetGlyph(this ScanCategory category) => category switch
    {
        ScanCategory.UserCaches => "\uEDA2",    // HardDrive
        ScanCategory.AppData => "\uE8B7",       // Folder
        ScanCategory.SystemLogs => "\uE9F9",    // Diagnostic / Report
        ScanCategory.Downloads => "\uE896",     // Download
        ScanCategory.InstalledApps => "\uE74C", // Apps / AllApps
        ScanCategory.DevCaches => "\uEC7A",     // DeveloperTools
        ScanCategory.WindowsUpdate => "\uE777", // UpdateRestore
        _ => "\uE8B7"
    };

    /// <summary>
    /// Sensitive categories default to unchecked items so nothing is accidentally deleted.
    /// </summary>
    public static bool IsSensitive(this ScanCategory category) => category switch
    {
        ScanCategory.Downloads or ScanCategory.InstalledApps or ScanCategory.AppData or ScanCategory.WindowsUpdate => true,
        ScanCategory.UserCaches or ScanCategory.SystemLogs or ScanCategory.DevCaches => false,
        _ => true
    };
}
