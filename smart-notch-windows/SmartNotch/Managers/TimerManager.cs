using System.Windows.Threading;
using SmartNotch.Core;

namespace SmartNotch.Managers;

/// <summary>
/// Temporizador rápido con presets, progreso y alerta visual/notificación al finalizar.
/// </summary>
public sealed class TimerManager : ObservableObject, IDisposable
{
    public static readonly int[] PresetsMinutes = [5, 15, 25, 45];

    private readonly DispatcherTimer _timer;
    private int _totalSeconds;
    private int _remainingSeconds;
    private bool _isRunning;
    private bool _isFinished;

    public int TotalSeconds
    {
        get => _totalSeconds;
        private set
        {
            if (SetProperty(ref _totalSeconds, value))
            {
                OnPropertyChanged(nameof(ProgressFraction));
            }
        }
    }

    public int RemainingSeconds
    {
        get => _remainingSeconds;
        private set
        {
            if (SetProperty(ref _remainingSeconds, value))
            {
                OnPropertyChanged(nameof(FormattedRemaining));
                OnPropertyChanged(nameof(ShortLabel));
                OnPropertyChanged(nameof(ProgressFraction));
            }
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(IsActive));
            }
        }
    }

    public bool IsFinished
    {
        get => _isFinished;
        private set
        {
            if (SetProperty(ref _isFinished, value))
            {
                OnPropertyChanged(nameof(IsActive));
            }
        }
    }

    public bool IsActive => IsRunning || IsFinished || RemainingSeconds > 0;

    public double ProgressFraction =>
        TotalSeconds > 0 ? Math.Clamp(1.0 - ((double)RemainingSeconds / TotalSeconds), 0.0, 1.0) : 0.0;

    public string FormattedRemaining
    {
        get
        {
            var ts = TimeSpan.FromSeconds(Math.Max(0, RemainingSeconds));
            return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
        }
    }

    public string ShortLabel => IsFinished ? "¡Listo!" : FormattedRemaining;

    public event Action? TimerCompleted;

    public TimerManager()
    {
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += OnTick;
    }

    public void StartMinutes(int minutes)
    {
        if (minutes <= 0) return;
        StartSeconds(minutes * 60);
    }

    public void StartSeconds(int seconds)
    {
        if (seconds <= 0) return;
        TotalSeconds = seconds;
        RemainingSeconds = seconds;
        IsFinished = false;
        IsRunning = true;
        _timer.Start();
    }

    public void TogglePause()
    {
        if (IsFinished || TotalSeconds <= 0) return;
        if (IsRunning)
        {
            _timer.Stop();
            IsRunning = false;
        }
        else if (RemainingSeconds > 0)
        {
            _timer.Start();
            IsRunning = true;
        }
    }

    public void Reset()
    {
        _timer.Stop();
        IsRunning = false;
        IsFinished = false;
        TotalSeconds = 0;
        RemainingSeconds = 0;
    }

    internal void StepTick()
    {
        if (!IsRunning) return;
        if (RemainingSeconds > 1)
        {
            RemainingSeconds--;
            return;
        }

        RemainingSeconds = 0;
        IsRunning = false;
        IsFinished = true;
        _timer.Stop();
        NotificationManager.Shared.Notify("SmartNotch — Timer", "El temporizador ha finalizado.");
        TimerCompleted?.Invoke();
    }

    private void OnTick(object? sender, EventArgs e) => StepTick();

    public void Dispose()
    {
        _timer.Stop();
    }
}
