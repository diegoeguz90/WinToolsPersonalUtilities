namespace CleanWin.Core.Models;

public enum StartupScope
{
    CurrentUserRun,
    LocalMachineRun,
    StartupFolder,
    ScheduledTask
}

/// <summary>
/// Represents a third-party startup entry or scheduled task on Windows 11.
/// </summary>
public sealed record StartupItem(
    string Name,
    string Command,
    string Location,
    StartupScope Scope,
    bool IsEnabled,
    string? Publisher = null)
{
    public string ScopeDisplayName => Scope switch
    {
        StartupScope.CurrentUserRun => "Registro (Usuario)",
        StartupScope.LocalMachineRun => "Registro (Sistema)",
        StartupScope.StartupFolder => "Carpeta Inicio",
        StartupScope.ScheduledTask => "Tarea Programada",
        _ => Scope.ToString()
    };
}
