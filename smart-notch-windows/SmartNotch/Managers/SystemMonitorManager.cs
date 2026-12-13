using System.IO;
using System.Windows.Threading;
using SmartNotch.Core;

namespace SmartNotch.Managers;

public enum SystemAlertKind
{
    Cpu,
    Ram,
    Ssd
}

public sealed record SystemAlertInfo(SystemAlertKind Kind, string Title, double CurrentPercent)
{
    public string FormattedValue => $"{CurrentPercent:0}%";
}

/// <summary>
/// Monitor ligero de recursos del sistema en Windows 11 (CPU, RAM, SSD) con alertas por umbral.
/// </summary>
public sealed class SystemMonitorManager : ObservableObject, IDisposable
{
    private const int HistoryCapacity = 20;
    private readonly DispatcherTimer _sampleTimer;
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasCpuBaseline;

    private double _cpuUsage;
    private double _ramUsedGb;
    private double _ramTotalGb;
    private double _ramUsagePercent;
    private double _ssdUsedGb;
    private double _ssdTotalGb;
    private double _ssdUsagePercent;

    private double _cpuAlertThreshold = 85;
    private double _ramAlertThreshold = 85;
    private double _ssdAlertThreshold = 90;
    private SystemAlertInfo? _activeAlert;

    public double CpuUsage
    {
        get => _cpuUsage;
        private set => SetProperty(ref _cpuUsage, value);
    }

    public double[] CpuHistory { get; } = new double[HistoryCapacity];

    public double RamUsedGb
    {
        get => _ramUsedGb;
        private set => SetProperty(ref _ramUsedGb, value);
    }

    public double RamTotalGb
    {
        get => _ramTotalGb;
        private set => SetProperty(ref _ramTotalGb, value);
    }

    public double RamUsagePercent
    {
        get => _ramUsagePercent;
        private set => SetProperty(ref _ramUsagePercent, value);
    }

    public double SsdUsedGb
    {
        get => _ssdUsedGb;
        private set => SetProperty(ref _ssdUsedGb, value);
    }

    public double SsdTotalGb
    {
        get => _ssdTotalGb;
        private set => SetProperty(ref _ssdTotalGb, value);
    }

    public double SsdUsagePercent
    {
        get => _ssdUsagePercent;
        private set => SetProperty(ref _ssdUsagePercent, value);
    }

    public double CpuAlertThreshold
    {
        get => _cpuAlertThreshold;
        set
        {
            if (SetProperty(ref _cpuAlertThreshold, Math.Clamp(value, 50, 99)))
            {
                EvaluateAlerts();
            }
        }
    }

    public double RamAlertThreshold
    {
        get => _ramAlertThreshold;
        set
        {
            if (SetProperty(ref _ramAlertThreshold, Math.Clamp(value, 50, 99)))
            {
                EvaluateAlerts();
            }
        }
    }

    public double SsdAlertThreshold
    {
        get => _ssdAlertThreshold;
        set
        {
            if (SetProperty(ref _ssdAlertThreshold, Math.Clamp(value, 50, 99)))
            {
                EvaluateAlerts();
            }
        }
    }

    public SystemAlertInfo? ActiveAlert
    {
        get => _activeAlert;
        private set
        {
            if (SetProperty(ref _activeAlert, value))
            {
                OnPropertyChanged(nameof(HasActiveAlert));
            }
        }
    }

    public bool HasActiveAlert => ActiveAlert != null;

    public SystemMonitorManager()
    {
        _sampleTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _sampleTimer.Tick += (_, _) => SampleNow();
    }

    public void Start()
    {
        SampleNow();
        if (!_sampleTimer.IsEnabled)
        {
            _sampleTimer.Start();
        }
    }

    public void SampleNow()
    {
        SampleCpu();
        SampleMemory();
        SampleDisk();
        EvaluateAlerts();
    }

    private void SampleCpu()
    {
        if (!NativeMethods.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
        {
            return;
        }

        ulong idle = idleFt.ToUInt64();
        ulong kernel = kernelFt.ToUInt64();
        ulong user = userFt.ToUInt64();

        if (!_hasCpuBaseline)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasCpuBaseline = true;
            return;
        }

        ulong idleDelta = idle - _prevIdle;
        ulong kernelDelta = kernel - _prevKernel;
        ulong userDelta = user - _prevUser;

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        ulong total = kernelDelta + userDelta;
        if (total == 0) return;

        double usage = Math.Clamp((1.0 - ((double)idleDelta / total)) * 100.0, 0.0, 100.0);
        CpuUsage = usage;

        Array.Copy(CpuHistory, 1, CpuHistory, 0, HistoryCapacity - 1);
        CpuHistory[HistoryCapacity - 1] = usage;
        OnPropertyChanged(nameof(CpuHistory));
    }

    private void SampleMemory()
    {
        var mem = new NativeMethods.MEMORYSTATUSEX
        {
            dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>()
        };
        if (!NativeMethods.GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
        {
            return;
        }

        const double bytesPerGb = 1024.0 * 1024.0 * 1024.0;
        double totalGb = mem.ullTotalPhys / bytesPerGb;
        double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / bytesPerGb;

        RamTotalGb = totalGb;
        RamUsedGb = usedGb;
        RamUsagePercent = Math.Clamp((usedGb / totalGb) * 100.0, 0.0, 100.0);
    }

    private void SampleDisk()
    {
        try
        {
            string? root = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(root)) return;

            var drive = new DriveInfo(root);
            if (!drive.IsReady || drive.TotalSize <= 0) return;

            const double bytesPerGb = 1024.0 * 1024.0 * 1024.0;
            double totalGb = drive.TotalSize / bytesPerGb;
            double freeGb = drive.AvailableFreeSpace / bytesPerGb;
            double usedGb = Math.Max(0, totalGb - freeGb);

            SsdTotalGb = totalGb;
            SsdUsedGb = usedGb;
            SsdUsagePercent = Math.Clamp((usedGb / totalGb) * 100.0, 0.0, 100.0);
        }
        catch
        {
        }
    }

    internal void EvaluateAlerts()
    {
        if (CpuUsage >= CpuAlertThreshold)
        {
            ActiveAlert = new SystemAlertInfo(SystemAlertKind.Cpu, "CPU elevada", CpuUsage);
        }
        else if (RamUsagePercent >= RamAlertThreshold)
        {
            ActiveAlert = new SystemAlertInfo(SystemAlertKind.Ram, "RAM elevada", RamUsagePercent);
        }
        else if (SsdUsagePercent >= SsdAlertThreshold)
        {
            ActiveAlert = new SystemAlertInfo(SystemAlertKind.Ssd, "SSD casi lleno", SsdUsagePercent);
        }
        else
        {
            ActiveAlert = null;
        }
    }

    public void Dispose()
    {
        _sampleTimer.Stop();
    }
}
