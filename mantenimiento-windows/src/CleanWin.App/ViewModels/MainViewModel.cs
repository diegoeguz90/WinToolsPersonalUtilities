using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using CleanWin.Core.Models;
using CleanWin.Core.Services;

namespace CleanWin.App.ViewModels;

public enum SidebarSection
{
    Dashboard,
    Results,
    Uninstaller,
    Health,
    Settings
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly DiskSpaceService _diskSpaceService = new();
    private readonly ScannerService _scannerService = new();
    private readonly CleanerService _cleanerService = new();
    private readonly UninstallerService _uninstallerService = new();
    private readonly HealthService _healthService = new();
    private readonly PermissionService _permissionService = new();
    private readonly SoundService _soundService = new();

    private SidebarSection _selectedSection = SidebarSection.Dashboard;
    private DiskSpaceInfo? _diskSpace;
    private bool _isScanning;
    private double _scanProgress;
    private string _scanStatusText = string.Empty;
    private bool _cleanPermanently;
    private bool _showDryRunModal;
    private DryRunSummary? _dryRunSummary;
    private string? _lastCleanBanner;
    private bool _lastErrorNeedsPermission;
    private bool _isAdministrator;

    private InstalledAppInfo? _selectedApp;
    private InstalledAppInfo? _inspectedApp;
    private string _appSearchQuery = string.Empty;
    private string _maintenanceLog = string.Empty;
    private bool _isRunningMaintenance;

    private int _minimumAgeDays;
    private int _largeFileThresholdMB = 500;
    private string _newExcludedPath = string.Empty;
    private string _newCustomScanPath = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<FileNode> ScanResults { get; } = [];
    public ObservableCollection<InstalledAppInfo> InstalledApps { get; } = [];
    public ObservableCollection<StartupItem> StartupItems { get; } = [];
    public ObservableCollection<string> ExcludedPaths { get; } = [];
    public ObservableCollection<string> CustomScanPaths { get; } = [];

    public ICommand StartScanCommand { get; }
    public ICommand RefreshDiskSpaceCommand { get; }
    public ICommand PrepareDryRunCommand { get; }
    public ICommand ConfirmCleanCommand { get; }
    public ICommand CancelDryRunCommand { get; }
    public ICommand DismissBannerCommand { get; }
    public ICommand RestartAsAdminCommand { get; }
    public ICommand RefreshAppsCommand { get; }
    public ICommand UninstallSelectedAppCommand { get; }
    public ICommand RefreshHealthCommand { get; }
    public ICommand RunWingetMaintenanceCommand { get; }
    public ICommand RunDevMaintenanceCommand { get; }
    public ICommand RunDnsFlushCommand { get; }
    public ICommand AddExcludedPathCommand { get; }
    public ICommand RemoveExcludedPathCommand { get; }
    public ICommand AddCustomScanPathCommand { get; }
    public ICommand RemoveCustomScanPathCommand { get; }

    public MainViewModel()
    {
        StartScanCommand = new RelayCommand(async () => await StartScanAsync(), () => !IsScanning);
        RefreshDiskSpaceCommand = new RelayCommand(RefreshDiskSpace);
        PrepareDryRunCommand = new RelayCommand(PrepareDryRun, () => TotalSelectedBytes > 0 && !IsScanning);
        ConfirmCleanCommand = new RelayCommand(async () => await ExecuteCleanAsync(), () => DryRunSummary is not null);
        CancelDryRunCommand = new RelayCommand(() => ShowDryRunModal = false);
        DismissBannerCommand = new RelayCommand(() =>
        {
            LastCleanBanner = null;
            LastErrorNeedsPermission = false;
        });
        RestartAsAdminCommand = new RelayCommand(RestartAsAdministrator);
        RefreshAppsCommand = new RelayCommand(async () => await LoadInstalledAppsAsync());
        UninstallSelectedAppCommand = new RelayCommand(async () => await UninstallInspectedAppAsync(), () => InspectedApp is not null);
        RefreshHealthCommand = new RelayCommand(async () => await LoadStartupItemsAsync());
        RunWingetMaintenanceCommand = new RelayCommand(async () => await RunMaintenanceAsync(() => _healthService.RunWingetMaintenanceAsync()), () => !IsRunningMaintenance);
        RunDevMaintenanceCommand = new RelayCommand(async () => await RunMaintenanceAsync(() => _healthService.RunDevEnvironmentMaintenanceAsync()), () => !IsRunningMaintenance);
        RunDnsFlushCommand = new RelayCommand(async () => await RunMaintenanceAsync(() => _healthService.RunDnsFlushAsync()), () => !IsRunningMaintenance);

        AddExcludedPathCommand = new RelayCommand(() =>
        {
            if (!string.IsNullOrWhiteSpace(NewExcludedPath))
            {
                ExcludedPaths.Add(NewExcludedPath.Trim());
                NewExcludedPath = string.Empty;
            }
        });
        RemoveExcludedPathCommand = new RelayCommand(p =>
        {
            if (p is string path) ExcludedPaths.Remove(path);
        });
        AddCustomScanPathCommand = new RelayCommand(() =>
        {
            if (!string.IsNullOrWhiteSpace(NewCustomScanPath))
            {
                CustomScanPaths.Add(NewCustomScanPath.Trim());
                NewCustomScanPath = string.Empty;
            }
        });
        RemoveCustomScanPathCommand = new RelayCommand(p =>
        {
            if (p is string path) CustomScanPaths.Remove(path);
        });

        IsAdministrator = _permissionService.IsAdministrator();
        RefreshDiskSpace();
        _ = LoadInstalledAppsAsync();
        _ = LoadStartupItemsAsync();
    }

    public SidebarSection SelectedSection
    {
        get => _selectedSection;
        set => SetField(ref _selectedSection, value);
    }

    public DiskSpaceInfo? DiskSpace
    {
        get => _diskSpace;
        private set
        {
            if (SetField(ref _diskSpace, value))
            {
                OnPropertyChanged(nameof(DiskSummaryText));
                OnPropertyChanged(nameof(UsedFormatted));
                OnPropertyChanged(nameof(AvailableFormatted));
                OnPropertyChanged(nameof(PurgeableFormatted));
            }
        }
    }

    public string DiskSummaryText => DiskSpace is null
        ? "No disponible"
        : $"{ByteFormatter.Format(DiskSpace.UsedBytes)} usados de {ByteFormatter.Format(DiskSpace.TotalBytes)}";

    public string UsedFormatted => DiskSpace is null ? "0 B" : ByteFormatter.Format(DiskSpace.UsedBytes);
    public string AvailableFormatted => DiskSpace is null ? "0 B" : ByteFormatter.Format(DiskSpace.AvailableBytes);
    public string PurgeableFormatted => DiskSpace is null ? "0 B" : ByteFormatter.Format(DiskSpace.PurgeableBytes);

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetField(ref _isScanning, value))
                RelayCommand.RaiseCanExecuteChanged();
        }
    }

    public double ScanProgress
    {
        get => _scanProgress;
        private set
        {
            if (SetField(ref _scanProgress, value))
                OnPropertyChanged(nameof(ScanProgressPercent));
        }
    }

    public string ScanProgressPercent => $"{(int)(ScanProgress * 100)}%";

    public string ScanStatusText
    {
        get => _scanStatusText;
        private set => SetField(ref _scanStatusText, value);
    }

    public long TotalSelectedBytes => ScanResults.Sum(n => n.SelectedBytes);
    public int TotalSelectedCount => ScanResults.Sum(n => n.SelectedLeafCount);
    public string TotalSelectedFormatted => ByteFormatter.Format(TotalSelectedBytes);

    public bool CleanPermanently
    {
        get => _cleanPermanently;
        set => SetField(ref _cleanPermanently, value);
    }

    public bool ShowDryRunModal
    {
        get => _showDryRunModal;
        set => SetField(ref _showDryRunModal, value);
    }

    public DryRunSummary? DryRunSummary
    {
        get => _dryRunSummary;
        private set
        {
            if (SetField(ref _dryRunSummary, value))
            {
                OnPropertyChanged(nameof(DryRunSummaryText));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string DryRunSummaryText => DryRunSummary is null
        ? string.Empty
        : $"{DryRunSummary.TotalItems} elementos ({ByteFormatter.Format(DryRunSummary.TotalBytes)}) serán " +
          (DryRunSummary.Permanently ? "eliminados permanentemente." : "enviados a la Papelera de reciclaje.");

    public string? LastCleanBanner
    {
        get => _lastCleanBanner;
        set => SetField(ref _lastCleanBanner, value);
    }

    public bool LastErrorNeedsPermission
    {
        get => _lastErrorNeedsPermission;
        set => SetField(ref _lastErrorNeedsPermission, value);
    }

    public bool IsAdministrator
    {
        get => _isAdministrator;
        private set => SetField(ref _isAdministrator, value);
    }

    public bool SoundEnabled
    {
        get => _soundService.IsEnabled;
        set
        {
            _soundService.IsEnabled = value;
            OnPropertyChanged();
        }
    }

    public int MinimumAgeDays
    {
        get => _minimumAgeDays;
        set => SetField(ref _minimumAgeDays, Math.Max(0, value));
    }

    public int LargeFileThresholdMB
    {
        get => _largeFileThresholdMB;
        set => SetField(ref _largeFileThresholdMB, Math.Max(1, value));
    }

    public string NewExcludedPath
    {
        get => _newExcludedPath;
        set => SetField(ref _newExcludedPath, value);
    }

    public string NewCustomScanPath
    {
        get => _newCustomScanPath;
        set => SetField(ref _newCustomScanPath, value);
    }

    public InstalledAppInfo? SelectedApp
    {
        get => _selectedApp;
        set
        {
            if (SetField(ref _selectedApp, value) && value is not null)
            {
                _ = InspectSelectedAppAsync(value);
            }
        }
    }

    public InstalledAppInfo? InspectedApp
    {
        get => _inspectedApp;
        private set
        {
            if (SetField(ref _inspectedApp, value))
                RelayCommand.RaiseCanExecuteChanged();
        }
    }

    public string AppSearchQuery
    {
        get => _appSearchQuery;
        set
        {
            if (SetField(ref _appSearchQuery, value))
                FilterApps();
        }
    }

    public string MaintenanceLog
    {
        get => _maintenanceLog;
        private set => SetField(ref _maintenanceLog, value);
    }

    public bool IsRunningMaintenance
    {
        get => _isRunningMaintenance;
        private set
        {
            if (SetField(ref _isRunningMaintenance, value))
                RelayCommand.RaiseCanExecuteChanged();
        }
    }

    private List<InstalledAppInfo> _allApps = [];

    public void RefreshDiskSpace()
    {
        try
        {
            DiskSpace = _diskSpaceService.CurrentDiskSpace();
        }
        catch
        {
            DiskSpace = null;
        }
    }

    public void RecalculateSelection()
    {
        OnPropertyChanged(nameof(TotalSelectedBytes));
        OnPropertyChanged(nameof(TotalSelectedCount));
        OnPropertyChanged(nameof(TotalSelectedFormatted));
        RelayCommand.RaiseCanExecuteChanged();
    }

    private ScanConfig BuildScanConfig() => new()
    {
        MinimumAgeDays = MinimumAgeDays,
        LargeFileThresholdMB = LargeFileThresholdMB,
        ExcludedPaths = ExcludedPaths.ToList(),
        CustomScanPaths = CustomScanPaths.ToList()
    };

    private async Task StartScanAsync()
    {
        IsScanning = true;
        ScanProgress = 0;
        ScanStatusText = "Iniciando diagnóstico en Windows 11...";
        ScanResults.Clear();
        RecalculateSelection();

        var progress = new Progress<ScanProgress>(p =>
        {
            ScanProgress = p.Fraction;
            ScanStatusText = $"Escaneando: {p.CurrentLabel} ({p.CompletedCategories}/{p.TotalCategories})";
        });

        var results = await _scannerService.ScanAsync(BuildScanConfig(), progress);
        foreach (var node in results)
        {
            HookNodePropertyChanged(node);
            ScanResults.Add(node);
        }

        ScanProgress = 1.0;
        ScanStatusText = $"Diagnóstico completado ({results.Count} categorías con elementos).";
        IsScanning = false;
        RecalculateSelection();
        _soundService.PlayScanComplete();
    }

    private void HookNodePropertyChanged(FileNode node)
    {
        node.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(FileNode.IsSelected) or nameof(FileNode.IsChecked))
                RecalculateSelection();
        };
        foreach (var child in node.Children)
            HookNodePropertyChanged(child);
    }

    private void PrepareDryRun()
    {
        DryRunSummary = _cleanerService.BuildDryRunSummary(ScanResults, CleanPermanently);
        ShowDryRunModal = true;
    }

    private async Task ExecuteCleanAsync()
    {
        if (DryRunSummary is null) return;
        ShowDryRunModal = false;

        var result = await _cleanerService.CleanAsync(DryRunSummary.Targets, DryRunSummary.Permanently, BuildScanConfig());
        _soundService.PlayCleanComplete();
        RefreshDiskSpace();

        LastErrorNeedsPermission = result.HadPermissionFailure && !IsAdministrator;
        LastCleanBanner = result.Failures.Count == 0
            ? $"Limpieza completada: {result.DeletedCount} elementos ({ByteFormatter.Format(result.FreedBytes)} liberados)."
            : $"Limpieza parcial: {result.DeletedCount} eliminados ({ByteFormatter.Format(result.FreedBytes)}), {result.Failures.Count} con error.";

        await StartScanAsync();
    }

    private async Task LoadInstalledAppsAsync()
    {
        var apps = await Task.Run(() => _uninstallerService.ListApplications());
        _allApps = apps;
        FilterApps();
    }

    private void FilterApps()
    {
        InstalledApps.Clear();
        var filtered = string.IsNullOrWhiteSpace(AppSearchQuery)
            ? _allApps
            : _allApps.Where(a => a.Name.Contains(AppSearchQuery, StringComparison.OrdinalIgnoreCase));

        foreach (var app in filtered)
            InstalledApps.Add(app);
    }

    private async Task InspectSelectedAppAsync(InstalledAppInfo app)
    {
        InspectedApp = await Task.Run(() => _uninstallerService.InspectApp(app));
    }

    private async Task UninstallInspectedAppAsync()
    {
        if (InspectedApp is null) return;
        var confirm = MessageBox.Show(
            $"¿Desinstalar '{InspectedApp.Name}' y {InspectedApp.AssociatedItems.Count(i => i.IsSelected)} restos ({ByteFormatter.Format(InspectedApp.TotalReclaimableBytes)})?",
            "Confirmar desinstalación limpia",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        var result = await _uninstallerService.UninstallAsync(InspectedApp, CleanPermanently);
        _soundService.PlayCleanComplete();
        RefreshDiskSpace();

        LastErrorNeedsPermission = result.HadPermissionFailure && !IsAdministrator;
        LastCleanBanner = $"Desinstalación de '{InspectedApp.Name}': {result.DeletedCount} elementos ({ByteFormatter.Format(result.FreedBytes)} liberados).";
        InspectedApp = null;
        await LoadInstalledAppsAsync();
    }

    private async Task LoadStartupItemsAsync()
    {
        var items = await Task.Run(() => _healthService.ListStartupItems());
        StartupItems.Clear();
        foreach (var item in items)
            StartupItems.Add(item);
    }

    private async Task RunMaintenanceAsync(Func<Task<string>> action)
    {
        IsRunningMaintenance = true;
        MaintenanceLog = "Ejecutando tarea de mantenimiento...";
        MaintenanceLog = await action();
        IsRunningMaintenance = false;
    }

    private static void RestartAsAdministrator()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;

            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = true,
                Verb = "runas"
            });
            Application.Current.Shutdown();
        }
        catch
        {
            // User cancelled UAC prompt
        }
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
