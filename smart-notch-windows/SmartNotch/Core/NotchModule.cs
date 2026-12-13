namespace SmartNotch.Core;

/// <summary>
/// Identificador único de cada módulo inteligente dentro de la Isla Dinámica.
/// (Agenda se reserva para una iteración futura.)
/// </summary>
public enum NotchModuleID
{
    Music,
    Shelf,
    Clipboard,
    Timer,
    System
}

public static class NotchModuleIDExtensions
{
    public static string GetTitle(this NotchModuleID id) => id switch
    {
        NotchModuleID.Music => "Música",
        NotchModuleID.Shelf => "Bandeja",
        NotchModuleID.Clipboard => "Portapapeles",
        NotchModuleID.Timer => "Timer",
        NotchModuleID.System => "Monitor",
        _ => id.ToString()
    };

    /// <summary>
    /// Glifo Segoe Fluent Icons (Windows 11) para cada módulo.
    /// </summary>
    public static string GetGlyph(this NotchModuleID id) => id switch
    {
        NotchModuleID.Music => "\uE8D6",     // MusicNote
        NotchModuleID.Shelf => "\uE8B7",     // Folder / Tray
        NotchModuleID.Clipboard => "\uE77F", // Paste / Clipboard
        NotchModuleID.Timer => "\uE916",     // Stopwatch / Timer
        NotchModuleID.System => "\uE9D9",    // Diagnostic / CPU
        _ => "\uE946"
    };
}

/// <summary>
/// Modo de selección de pantalla para mostrar la Isla Dinámica.
/// </summary>
public enum ScreenDisplayMode
{
    PrimaryScreen,
    AllScreens
}

public static class ScreenDisplayModeExtensions
{
    public static string GetTitle(this ScreenDisplayMode mode) => mode switch
    {
        ScreenDisplayMode.PrimaryScreen => "Solo pantalla principal",
        ScreenDisplayMode.AllScreens => "Todas las pantallas",
        _ => mode.ToString()
    };
}
