using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using SmartNotch.Managers;

namespace SmartNotch.Core;

internal sealed class NotchSettingsDto
{
    public List<NotchModuleID>? EnabledModules { get; set; }
    public ScreenDisplayMode? ScreenDisplayMode { get; set; }
    public double? HoverDelay { get; set; }
    public bool? SystemNotificationsEnabled { get; set; }
    public double? CpuThreshold { get; set; }
    public double? RamThreshold { get; set; }
    public double? SsdThreshold { get; set; }
}

/// <summary>
/// Estado central de la Isla Dinámica, coordinación de módulos y preferencias persistentes.
/// </summary>
public sealed class NotchViewModel : ObservableObject, IDisposable
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "SmartNotch";

    private readonly string _settingsPath;
    private bool _isExpanded;
    private bool _isPinned;
    private bool _isHovering;
    private bool _isDragTargeted;
    private NotchModuleID _activeModule = NotchModuleID.Music;
    private ScreenDisplayMode _screenDisplayMode = ScreenDisplayMode.PrimaryScreen;
    private double _hoverDelay = 0.18;
    private bool _launchAtLogin;

    public HashSet<NotchModuleID> EnabledModules { get; } = [.. Enum.GetValues<NotchModuleID>()];

    public MusicController MusicController { get; } = new();
    public ShelfManager ShelfManager { get; }
    public ClipboardManager ClipboardManager { get; } = new();
    public TimerManager TimerManager { get; } = new();
    public SystemMonitorManager SystemMonitor { get; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        private set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                ExpansionChanged?.Invoke(value);
            }
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    public bool IsHovering
    {
        get => _isHovering;
        set => SetProperty(ref _isHovering, value);
    }

    public bool IsDragTargeted
    {
        get => _isDragTargeted;
        set => SetProperty(ref _isDragTargeted, value);
    }

    public NotchModuleID ActiveModule
    {
        get => _activeModule;
        set => SetProperty(ref _activeModule, value);
    }

    public ScreenDisplayMode ScreenDisplayMode
    {
        get => _screenDisplayMode;
        set
        {
            if (SetProperty(ref _screenDisplayMode, value))
            {
                SaveSettings();
                ScreenModeChanged?.Invoke();
            }
        }
    }

    public double HoverDelay
    {
        get => _hoverDelay;
        set
        {
            double clamped = Math.Clamp(value, 0.05, 0.60);
            if (SetProperty(ref _hoverDelay, clamped))
            {
                SaveSettings();
            }
        }
    }

    public bool LaunchAtLogin
    {
        get => _launchAtLogin;
        set
        {
            if (SetProperty(ref _launchAtLogin, value))
            {
                ApplyLaunchAtLogin(value);
            }
        }
    }

    public IReadOnlyList<NotchModuleID> VisibleModules =>
        Enum.GetValues<NotchModuleID>().Where(m => EnabledModules.Contains(m)).ToList();

    public bool HasActiveWings
    {
        get
        {
            bool musicWing = IsModuleEnabled(NotchModuleID.Music) && MusicController.HasTrack;
            bool timerWing = IsModuleEnabled(NotchModuleID.Timer) && (TimerManager.IsRunning || TimerManager.IsFinished);
            bool shelfWing = IsModuleEnabled(NotchModuleID.Shelf) && ShelfManager.HasItems;
            bool systemWing = IsModuleEnabled(NotchModuleID.System) && SystemMonitor.HasActiveAlert;
            return musicWing || timerWing || shelfWing || systemWing;
        }
    }

    public event Action? ScreenModeChanged;
    public event Action<bool>? ExpansionChanged;
    public event Action? WingsChanged;

    public NotchViewModel(string? settingsPath = null, string? shelfDirectory = null)
    {
        _settingsPath = settingsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmartNotch",
            "settings.json");

        ShelfManager = new ShelfManager(shelfDirectory);

        LoadSettings();
        _launchAtLogin = ReadLaunchAtLogin();
        SetupBindings();
    }

    public async Task StartManagersAsync()
    {
        ClipboardManager.Start();
        SystemMonitor.Start();
        await MusicController.StartAsync();
    }

    private void SetupBindings()
    {
        MusicController.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MusicController.HasTrack) or nameof(MusicController.TrackTitle) or nameof(MusicController.IsPlaying))
            {
                RaiseWingsChanged();
            }
        };

        TimerManager.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(TimerManager.IsRunning) or nameof(TimerManager.IsFinished) or nameof(TimerManager.ShortLabel))
            {
                RaiseWingsChanged();
            }
        };

        ShelfManager.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShelfManager.HasItems))
            {
                RaiseWingsChanged();
            }
        };

        SystemMonitor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SystemMonitorManager.HasActiveAlert))
            {
                RaiseWingsChanged();
            }
            if (e.PropertyName is nameof(SystemMonitorManager.CpuAlertThreshold)
                or nameof(SystemMonitorManager.RamAlertThreshold)
                or nameof(SystemMonitorManager.SsdAlertThreshold))
            {
                SaveSettings();
            }
        };

        NotificationManager.Shared.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NotificationManager.IsSystemNotificationsEnabled))
            {
                SaveSettings();
            }
        };

        TimerManager.TimerCompleted += () =>
        {
            if (!IsModuleEnabled(NotchModuleID.Timer)) return;
            ActiveModule = NotchModuleID.Timer;
            SetExpanded(true);
        };
    }

    private void RaiseWingsChanged()
    {
        OnPropertyChanged(nameof(HasActiveWings));
        WingsChanged?.Invoke();
    }

    public bool IsModuleEnabled(NotchModuleID module) => EnabledModules.Contains(module);

    public void SetModuleEnabled(NotchModuleID module, bool enabled)
    {
        if (enabled)
        {
            if (!EnabledModules.Add(module)) return;
        }
        else
        {
            if (EnabledModules.Count <= 1 || !EnabledModules.Remove(module)) return;
            if (ActiveModule == module)
            {
                ActiveModule = VisibleModules.First();
            }
        }

        OnPropertyChanged(nameof(VisibleModules));
        RaiseWingsChanged();
        SaveSettings();
    }

    public void SetExpanded(bool expanded)
    {
        if (expanded && !VisibleModules.Contains(ActiveModule))
        {
            ActiveModule = VisibleModules.First();
        }
        IsExpanded = expanded;
    }

    public void TogglePin()
    {
        IsPinned = !IsPinned;
        SetExpanded(IsPinned);
    }

    public void CollapseIfUnpinned()
    {
        if (!IsPinned && !IsHovering && !IsDragTargeted)
        {
            SetExpanded(false);
        }
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return;
            string json = File.ReadAllText(_settingsPath);
            var dto = JsonSerializer.Deserialize<NotchSettingsDto>(json);
            if (dto == null) return;

            if (dto.EnabledModules is { Count: > 0 })
            {
                EnabledModules.Clear();
                foreach (var mod in dto.EnabledModules)
                {
                    EnabledModules.Add(mod);
                }
            }

            if (dto.ScreenDisplayMode.HasValue)
            {
                _screenDisplayMode = dto.ScreenDisplayMode.Value;
            }

            if (dto.HoverDelay is > 0)
            {
                _hoverDelay = Math.Clamp(dto.HoverDelay.Value, 0.05, 0.60);
            }

            if (dto.SystemNotificationsEnabled.HasValue)
            {
                NotificationManager.Shared.IsSystemNotificationsEnabled = dto.SystemNotificationsEnabled.Value;
            }

            if (dto.CpuThreshold.HasValue) SystemMonitor.CpuAlertThreshold = dto.CpuThreshold.Value;
            if (dto.RamThreshold.HasValue) SystemMonitor.RamAlertThreshold = dto.RamThreshold.Value;
            if (dto.SsdThreshold.HasValue) SystemMonitor.SsdAlertThreshold = dto.SsdThreshold.Value;
        }
        catch
        {
            // Usar valores por defecto si el archivo de configuración está corrupto.
        }
    }

    public void SaveSettings()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var dto = new NotchSettingsDto
            {
                EnabledModules = EnabledModules.ToList(),
                ScreenDisplayMode = ScreenDisplayMode,
                HoverDelay = HoverDelay,
                SystemNotificationsEnabled = NotificationManager.Shared.IsSystemNotificationsEnabled,
                CpuThreshold = SystemMonitor.CpuAlertThreshold,
                RamThreshold = SystemMonitor.RamAlertThreshold,
                SsdThreshold = SystemMonitor.SsdAlertThreshold
            };

            string json = JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
        }
    }

    private static bool ReadLaunchAtLogin()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            return key?.GetValue(AppRegistryName) != null;
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyLaunchAtLogin(bool enabled)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key == null) return;

            if (enabled)
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppRegistryName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(AppRegistryName, throwOnMissingValue: false);
            }
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        MusicController.Dispose();
        ClipboardManager.Dispose();
        TimerManager.Dispose();
        SystemMonitor.Dispose();
    }
}
