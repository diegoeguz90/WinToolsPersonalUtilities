namespace PomodoroGlass.Core.IPC;

public static class BlockerConstants
{
    public const string ServiceName = "PomodoroGlassBlocker";
    public const string ServiceDisplayName = "Pomodoro Glass Blocker Service";
    public const string ServiceDescription = "Servicio privilegiado para bloqueo de dominios durante sesiones Pomodoro (hosts + firewall).";
    public const string PipeName = "PomodoroGlassBlockerPipe";

    public const string BeginMarker = "# BEGIN POMODORO_GLASS_BLOCKER";
    public const string EndMarker = "# END POMODORO_GLASS_BLOCKER";

    public static string DefaultHostsFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
}

public enum BlockerCommand
{
    Ping,
    ApplyBlock,
    ClearBlock,
    DisableBrowserDoh,
    GetBrowserDohStatus
}

public sealed class BlockerRequest
{
    public BlockerCommand Command { get; set; }
    public List<string> Domains { get; set; } = [];
}

public sealed class BlockerResponse
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public bool DohDisabledInAllInstalledBrowsers { get; set; }
    public List<string> AffectedBrowsers { get; set; } = [];

    public static BlockerResponse Ok(string? message = null) => new()
    {
        Success = true,
        ErrorMessage = message
    };

    public static BlockerResponse Fail(string error) => new()
    {
        Success = false,
        ErrorMessage = error
    };
}
