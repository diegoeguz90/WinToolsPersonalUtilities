namespace PomodoroGlass.Core.Models;

public enum PomodoroPhase
{
    Focus,
    ShortBreak,
    LongBreak
}

public static class PomodoroPhaseExtensions
{
    public static string GetTitle(this PomodoroPhase phase) => phase switch
    {
        PomodoroPhase.Focus => "Enfoque",
        PomodoroPhase.ShortBreak => "Descanso corto",
        PomodoroPhase.LongBreak => "Descanso largo",
        _ => "Enfoque"
    };

    public static bool IsBreak(this PomodoroPhase phase) => phase != PomodoroPhase.Focus;
}

public sealed class BlockedDomain
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Domain { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
}

public sealed class PomodoroSettings
{
    public int FocusMinutes { get; set; } = 25;
    public int ShortBreakMinutes { get; set; } = 5;
    public int LongBreakMinutes { get; set; } = 15;
    public int CyclesBeforeLongBreak { get; set; } = 4;

    public float SoundVolume { get; set; } = 0.7f;
    public bool IsMuted { get; set; }
    public bool TickTockEnabled { get; set; }
    public bool TransitionSoundsEnabled { get; set; } = true;
    public bool SystemNotificationsEnabled { get; set; } = true;

    public TimeSpan GetDuration(PomodoroPhase phase) => phase switch
    {
        PomodoroPhase.Focus => TimeSpan.FromMinutes(Math.Max(1, FocusMinutes)),
        PomodoroPhase.ShortBreak => TimeSpan.FromMinutes(Math.Max(1, ShortBreakMinutes)),
        PomodoroPhase.LongBreak => TimeSpan.FromMinutes(Math.Max(1, LongBreakMinutes)),
        _ => TimeSpan.FromMinutes(25)
    };
}

public sealed class PersistedAppState
{
    public PomodoroSettings Settings { get; set; } = new();
    public List<BlockedDomain> Domains { get; set; } = [];
}
