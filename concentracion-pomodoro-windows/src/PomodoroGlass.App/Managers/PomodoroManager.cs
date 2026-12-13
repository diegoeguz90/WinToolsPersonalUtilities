using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Win32;
using PomodoroGlass.Core.Models;
using PomodoroGlass.Core.Validation;

namespace PomodoroGlass.App.Managers;

public sealed class PomodoroManager : INotifyPropertyChanged, IDisposable
{
    private readonly DispatcherTimer _timer;
    private readonly SoundManager _soundManager;
    private readonly NotificationManager _notificationManager;
    private readonly BlockerClient _blockerClient;
    private readonly string _stateFilePath;

    private PomodoroPhase _currentPhase = PomodoroPhase.Focus;
    private bool _isRunning;
    private TimeSpan _remainingTime;
    private DateTimeOffset? _targetEndTime;
    private int _completedFocusCycles;
    private int _lastTickSecond = -1;

    public event PropertyChangedEventHandler? PropertyChanged;

    public PomodoroSettings Settings { get; private set; } = new();
    public ObservableCollection<BlockedDomain> Domains { get; } = [];
    public BlockerClient Blocker => _blockerClient;

    public PomodoroPhase CurrentPhase
    {
        get => _currentPhase;
        private set
        {
            if (_currentPhase != value)
            {
                _currentPhase = value;
                OnPropertyChanged(nameof(CurrentPhase));
                OnPropertyChanged(nameof(PhaseTitle));
                OnPropertyChanged(nameof(Progress));
            }
        }
    }

    public string PhaseTitle => CurrentPhase.GetTitle();

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (_isRunning != value)
            {
                _isRunning = value;
                OnPropertyChanged(nameof(IsRunning));
                OnPropertyChanged(nameof(PrimaryActionText));
            }
        }
    }

    public string PrimaryActionText => IsRunning ? "Pausar" : "Iniciar";

    public TimeSpan RemainingTime
    {
        get => _remainingTime;
        private set
        {
            if (_remainingTime != value)
            {
                _remainingTime = value;
                OnPropertyChanged(nameof(RemainingTime));
                OnPropertyChanged(nameof(FormattedTime));
                OnPropertyChanged(nameof(Progress));
            }
        }
    }

    public string FormattedTime
    {
        get
        {
            int totalSeconds = Math.Max(0, (int)Math.Ceiling(RemainingTime.TotalSeconds));
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            return $"{minutes:D2}:{seconds:D2}";
        }
    }

    public double Progress
    {
        get
        {
            double total = Settings.GetDuration(CurrentPhase).TotalSeconds;
            if (total <= 0)
            {
                return 0;
            }

            double elapsed = total - RemainingTime.TotalSeconds;
            return Math.Clamp(elapsed / total, 0.0, 1.0);
        }
    }

    public int CompletedFocusCycles
    {
        get => _completedFocusCycles;
        private set
        {
            if (_completedFocusCycles != value)
            {
                _completedFocusCycles = value;
                OnPropertyChanged(nameof(CompletedFocusCycles));
                OnPropertyChanged(nameof(CycleDisplayText));
            }
        }
    }

    public string CycleDisplayText =>
        $"Ciclo {Math.Min(CompletedFocusCycles + 1, Math.Max(1, Settings.CyclesBeforeLongBreak))} de {Math.Max(1, Settings.CyclesBeforeLongBreak)}";

    public PomodoroManager(SoundManager soundManager, NotificationManager notificationManager, BlockerClient blockerClient)
    {
        _soundManager = soundManager;
        _notificationManager = notificationManager;
        _blockerClient = blockerClient;

        string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PomodoroGlass");
        Directory.CreateDirectory(appData);
        _stateFilePath = Path.Combine(appData, "state.json");

        LoadState();
        _remainingTime = Settings.GetDuration(_currentPhase);

        _timer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _timer.Tick += OnTimerTick;

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public async Task InitializeAsync()
    {
        await _blockerClient.RefreshStatusAsync();
        // Fail-safe: ensure no stale block exists at startup.
        if (_blockerClient.IsServiceReady)
        {
            await _blockerClient.ClearBlockAsync();
        }
    }

    public async Task ToggleStartPauseAsync()
    {
        if (IsRunning)
        {
            Pause();
            await _blockerClient.ClearBlockAsync();
        }
        else
        {
            await StartAsync();
        }
    }

    public async Task StartAsync()
    {
        if (IsRunning)
        {
            return;
        }

        if (RemainingTime.TotalSeconds <= 0)
        {
            RemainingTime = Settings.GetDuration(CurrentPhase);
        }

        _targetEndTime = DateTimeOffset.UtcNow + RemainingTime;
        _lastTickSecond = (int)Math.Ceiling(RemainingTime.TotalSeconds);
        IsRunning = true;
        _timer.Start();

        if (Settings.TransitionSoundsEnabled)
        {
            if (CurrentPhase == PomodoroPhase.Focus)
            {
                _soundManager.PlayFocusStart(Settings.SoundVolume, Settings.IsMuted);
            }
            else
            {
                _soundManager.PlayBreakBell(Settings.SoundVolume, Settings.IsMuted);
            }
        }

        await SyncBlockerForCurrentStateAsync();
    }

    public void Pause()
    {
        if (!IsRunning)
        {
            return;
        }

        ReconcileRemainingTime();
        _targetEndTime = null;
        IsRunning = false;
        _timer.Stop();
    }

    public async Task ResetAsync()
    {
        Pause();
        RemainingTime = Settings.GetDuration(CurrentPhase);
        await _blockerClient.ClearBlockAsync();
    }

    public async Task SelectPhaseAsync(PomodoroPhase phase)
    {
        Pause();
        CurrentPhase = phase;
        RemainingTime = Settings.GetDuration(phase);
        await _blockerClient.ClearBlockAsync();
    }

    public async Task SkipPhaseAsync()
    {
        Pause();
        await AdvancePhaseAsync(autoStart: false, notify: false);
    }

    public bool TryAddDomain(string rawInput, out string? error)
    {
        string? normalized = DomainValidator.Normalize(rawInput);
        if (normalized is null)
        {
            error = "Dominio inválido. Usa un formato como youtube.com";
            return false;
        }

        if (Domains.Any(d => string.Equals(d.Domain, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            error = $"{normalized} ya está en la lista.";
            return false;
        }

        Domains.Add(new BlockedDomain { Domain = normalized, IsEnabled = true });
        SaveState();
        _ = SyncBlockerForCurrentStateAsync();
        error = null;
        return true;
    }

    public void ToggleDomain(BlockedDomain domain)
    {
        domain.IsEnabled = !domain.IsEnabled;
        SaveState();
        _ = SyncBlockerForCurrentStateAsync();
    }

    public void RemoveDomain(BlockedDomain domain)
    {
        if (Domains.Remove(domain))
        {
            SaveState();
            _ = SyncBlockerForCurrentStateAsync();
        }
    }

    public void UpdateSettings(Action<PomodoroSettings> updateAction)
    {
        updateAction(Settings);
        SaveState();

        if (!IsRunning)
        {
            RemainingTime = Settings.GetDuration(CurrentPhase);
        }

        OnPropertyChanged(nameof(Settings));
        OnPropertyChanged(nameof(CycleDisplayText));
        OnPropertyChanged(nameof(Progress));
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (!IsRunning || _targetEndTime is null)
        {
            return;
        }

        ReconcileRemainingTime();

        int currentSec = (int)Math.Ceiling(RemainingTime.TotalSeconds);
        if (Settings.TickTockEnabled && currentSec != _lastTickSecond && currentSec > 0)
        {
            _lastTickSecond = currentSec;
            _soundManager.PlayTick(Settings.SoundVolume, Settings.IsMuted);
        }

        if (RemainingTime <= TimeSpan.Zero)
        {
            Pause();
            await AdvancePhaseAsync(autoStart: false, notify: true);
        }
    }

    private void ReconcileRemainingTime()
    {
        if (_targetEndTime is null)
        {
            return;
        }

        TimeSpan diff = _targetEndTime.Value - DateTimeOffset.UtcNow;
        RemainingTime = diff > TimeSpan.Zero ? diff : TimeSpan.Zero;
    }

    private async Task AdvancePhaseAsync(bool autoStart, bool notify)
    {
        PomodoroPhase finished = CurrentPhase;
        PomodoroPhase next;

        if (finished == PomodoroPhase.Focus)
        {
            CompletedFocusCycles++;
            int cyclesTarget = Math.Max(1, Settings.CyclesBeforeLongBreak);
            if (CompletedFocusCycles >= cyclesTarget)
            {
                CompletedFocusCycles = 0;
                next = PomodoroPhase.LongBreak;
            }
            else
            {
                next = PomodoroPhase.ShortBreak;
            }
        }
        else
        {
            next = PomodoroPhase.Focus;
        }

        CurrentPhase = next;
        RemainingTime = Settings.GetDuration(next);

        await _blockerClient.ClearBlockAsync();

        if (Settings.TransitionSoundsEnabled)
        {
            _soundManager.PlayTransition(Settings.SoundVolume, Settings.IsMuted);
        }

        if (notify)
        {
            string title = finished == PomodoroPhase.Focus ? "¡Sesión de enfoque completada!" : "¡Descanso terminado!";
            string body = $"Siguiente fase: {next.GetTitle()}";
            _notificationManager.NotifyPhaseCompleted(title, body, Settings.SystemNotificationsEnabled);
        }

        if (autoStart)
        {
            await StartAsync();
        }
    }

    private async Task SyncBlockerForCurrentStateAsync()
    {
        if (IsRunning && CurrentPhase == PomodoroPhase.Focus)
        {
            List<string> activeDomains = Domains
                .Where(d => d.IsEnabled)
                .Select(d => d.Domain)
                .ToList();
            await _blockerClient.ApplyBlockAsync(activeDomains);
        }
        else
        {
            await _blockerClient.ClearBlockAsync();
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume && IsRunning)
        {
            System.Windows.Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                ReconcileRemainingTime();
                if (RemainingTime <= TimeSpan.Zero)
                {
                    Pause();
                    await AdvancePhaseAsync(autoStart: false, notify: true);
                }
            });
        }
    }

    private void LoadState()
    {
        try
        {
            if (File.Exists(_stateFilePath))
            {
                string json = File.ReadAllText(_stateFilePath);
                PersistedAppState? state = JsonSerializer.Deserialize<PersistedAppState>(json);
                if (state is not null)
                {
                    Settings = state.Settings ?? new PomodoroSettings();
                    Domains.Clear();
                    foreach (BlockedDomain d in state.Domains ?? [])
                    {
                        if (DomainValidator.IsValidDomain(d.Domain))
                        {
                            Domains.Add(d);
                        }
                    }
                    return;
                }
            }
        }
        catch
        {
            // Fall back to defaults if state file is corrupted.
        }

        Settings = new PomodoroSettings();
        Domains.Clear();
        Domains.Add(new BlockedDomain { Domain = "youtube.com", IsEnabled = true });
        Domains.Add(new BlockedDomain { Domain = "reddit.com", IsEnabled = false });
    }

    public void SaveState()
    {
        try
        {
            PersistedAppState state = new()
            {
                Settings = Settings,
                Domains = [.. Domains]
            };
            string json = JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_stateFilePath, json);
        }
        catch
        {
            // Ignore persistence errors.
        }
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _timer.Stop();
    }
}
