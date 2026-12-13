using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using PomodoroGlass.Core.IPC;

namespace PomodoroGlass.App.Managers;

public enum BlockerServiceStatus
{
    Unknown,
    NotInstalled,
    Stopped,
    Running
}

public sealed class BlockerClient : INotifyPropertyChanged
{
    private BlockerServiceStatus _serviceStatus = BlockerServiceStatus.Unknown;
    private bool _isBlockingActive;
    private int _blockedDomainCount;
    private string? _lastError;
    private bool _isDohDisabled;

    public event PropertyChangedEventHandler? PropertyChanged;

    public BlockerServiceStatus ServiceStatus
    {
        get => _serviceStatus;
        private set
        {
            if (_serviceStatus != value)
            {
                _serviceStatus = value;
                OnPropertyChanged(nameof(ServiceStatus));
                OnPropertyChanged(nameof(ServiceStatusText));
                OnPropertyChanged(nameof(IsServiceReady));
            }
        }
    }

    public bool IsServiceReady => ServiceStatus == BlockerServiceStatus.Running;

    public string ServiceStatusText => ServiceStatus switch
    {
        BlockerServiceStatus.Running => "Servicio activo",
        BlockerServiceStatus.Stopped => "Servicio detenido",
        BlockerServiceStatus.NotInstalled => "Servicio no autorizado",
        _ => "Comprobando servicio..."
    };

    public bool IsBlockingActive
    {
        get => _isBlockingActive;
        private set
        {
            if (_isBlockingActive != value)
            {
                _isBlockingActive = value;
                OnPropertyChanged(nameof(IsBlockingActive));
            }
        }
    }

    public int BlockedDomainCount
    {
        get => _blockedDomainCount;
        private set
        {
            if (_blockedDomainCount != value)
            {
                _blockedDomainCount = value;
                OnPropertyChanged(nameof(BlockedDomainCount));
            }
        }
    }

    public string? LastError
    {
        get => _lastError;
        private set
        {
            if (_lastError != value)
            {
                _lastError = value;
                OnPropertyChanged(nameof(LastError));
            }
        }
    }

    public bool IsDohDisabled
    {
        get => _isDohDisabled;
        private set
        {
            if (_isDohDisabled != value)
            {
                _isDohDisabled = value;
                OnPropertyChanged(nameof(IsDohDisabled));
            }
        }
    }

    public async Task RefreshStatusAsync()
    {
        ServiceStatus = QueryWindowsServiceStatus();

        if (ServiceStatus == BlockerServiceStatus.Running)
        {
            BlockerResponse ping = await SendAsync(new BlockerRequest { Command = BlockerCommand.Ping });
            if (!ping.Success)
            {
                LastError = ping.ErrorMessage;
            }
            else
            {
                LastError = null;
                BlockerResponse doh = await SendAsync(new BlockerRequest { Command = BlockerCommand.GetBrowserDohStatus });
                if (doh.Success)
                {
                    IsDohDisabled = doh.DohDisabledInAllInstalledBrowsers;
                }
            }
        }
    }

    public async Task<bool> ApplyBlockAsync(IReadOnlyList<string> domains)
    {
        if (domains.Count == 0)
        {
            return await ClearBlockAsync();
        }

        BlockerResponse response = await SendAsync(new BlockerRequest
        {
            Command = BlockerCommand.ApplyBlock,
            Domains = [.. domains]
        });

        if (response.Success)
        {
            IsBlockingActive = true;
            BlockedDomainCount = domains.Count;
            LastError = null;
            return true;
        }

        LastError = response.ErrorMessage;
        return false;
    }

    public async Task<bool> ClearBlockAsync()
    {
        BlockerResponse response = await SendAsync(new BlockerRequest
        {
            Command = BlockerCommand.ClearBlock
        });

        IsBlockingActive = false;
        BlockedDomainCount = 0;

        if (!response.Success)
        {
            LastError = response.ErrorMessage;
            return false;
        }

        LastError = null;
        return true;
    }

    public async Task<BlockerResponse> DisableBrowserDohAsync()
    {
        BlockerResponse response = await SendAsync(new BlockerRequest
        {
            Command = BlockerCommand.DisableBrowserDoh
        });

        if (response.Success)
        {
            IsDohDisabled = response.DohDisabledInAllInstalledBrowsers;
            LastError = null;
        }
        else
        {
            LastError = response.ErrorMessage;
        }

        return response;
    }

    public async Task<bool> InstallOrStartServiceAsync()
    {
        string? serviceExePath = ResolveServiceExecutablePath();
        if (serviceExePath is null)
        {
            LastError = "No se encontró PomodoroGlass.Service.exe junto a la aplicación.";
            return false;
        }

        string logPath = Path.Combine(Path.GetTempPath(), $"pomodoroglass_install_{Guid.NewGuid():N}.log");
        string escapedExe = serviceExePath.Replace("'", "''");
        string escapedDisplay = BlockerConstants.ServiceDisplayName.Replace("'", "''");
        string escapedDesc = BlockerConstants.ServiceDescription.Replace("'", "''");
        string escapedLog = logPath.Replace("'", "''");

        string psScript = $@"
$ErrorActionPreference = 'Stop'
try {{
    $svc = Get-Service -Name '{BlockerConstants.ServiceName}' -ErrorAction SilentlyContinue
    if ($svc) {{
        if ($svc.Status -ne 'Stopped') {{
            Stop-Service -Name '{BlockerConstants.ServiceName}' -Force -ErrorAction SilentlyContinue
            $svc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(5))
        }}
        & sc.exe delete '{BlockerConstants.ServiceName}' | Out-Null
        Start-Sleep -Milliseconds 500
    }}
    New-Service -Name '{BlockerConstants.ServiceName}' -BinaryPathName '""{escapedExe}""' -DisplayName '{escapedDisplay}' -Description '{escapedDesc}' -StartupType Automatic | Out-Null
    Start-Service -Name '{BlockerConstants.ServiceName}'
}} catch {{
    $_ | Out-File -FilePath '{escapedLog}' -Encoding utf8
    exit 1
}}
";

        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));

        try
        {
            using Process? proc = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            if (proc is null)
            {
                LastError = "No se pudo iniciar el proceso de autorización.";
                return false;
            }

            await proc.WaitForExitAsync();

            for (int i = 0; i < 6; i++)
            {
                await RefreshStatusAsync();
                if (ServiceStatus == BlockerServiceStatus.Running)
                {
                    return true;
                }
                await Task.Delay(400);
            }

            if (File.Exists(logPath))
            {
                string errText = (await File.ReadAllTextAsync(logPath)).Trim();
                if (!string.IsNullOrEmpty(errText))
                {
                    LastError = errText.Split('\n')[0].Trim();
                    return false;
                }
            }

            LastError = $"El servicio no quedó en ejecución (estado: {ServiceStatusText}).";
            return false;
        }
        catch (Win32Exception)
        {
            LastError = "Autorización cancelada por el usuario.";
            return false;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
        finally
        {
            if (File.Exists(logPath))
            {
                try { File.Delete(logPath); } catch { /* ignore */ }
            }
        }
    }

    private static string? ResolveServiceExecutablePath()
    {
        string baseDir = AppContext.BaseDirectory;
        string candidateSameDir = Path.Combine(baseDir, "PomodoroGlass.Service.exe");
        if (File.Exists(candidateSameDir))
        {
            return candidateSameDir;
        }

        // Development layout fallback: src/PomodoroGlass.App/bin/... -> src/PomodoroGlass.Service/bin/...
        DirectoryInfo? dir = new(baseDir);
        while (dir is not null)
        {
            string devCandidate = Path.Combine(dir.FullName, "src", "PomodoroGlass.Service", "bin", "Release", "net8.0-windows", "PomodoroGlass.Service.exe");
            if (File.Exists(devCandidate))
            {
                return devCandidate;
            }
            string devDebugCandidate = Path.Combine(dir.FullName, "src", "PomodoroGlass.Service", "bin", "Debug", "net8.0-windows", "PomodoroGlass.Service.exe");
            if (File.Exists(devDebugCandidate))
            {
                return devDebugCandidate;
            }
            dir = dir.Parent;
        }

        return null;
    }

    private static BlockerServiceStatus QueryWindowsServiceStatus()
    {
        try
        {
            using ServiceController sc = new(BlockerConstants.ServiceName);
            return sc.Status == ServiceControllerStatus.Running
                ? BlockerServiceStatus.Running
                : BlockerServiceStatus.Stopped;
        }
        catch (InvalidOperationException)
        {
            return BlockerServiceStatus.NotInstalled;
        }
        catch
        {
            return BlockerServiceStatus.Unknown;
        }
    }

    private static async Task<BlockerResponse> SendAsync(BlockerRequest request)
    {
        try
        {
            using NamedPipeClientStream client = new(".", BlockerConstants.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(1500).ConfigureAwait(false);

            using StreamWriter writer = new(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            using StreamReader reader = new(client, Encoding.UTF8, leaveOpen: true);

            string payload = JsonSerializer.Serialize(request);
            await writer.WriteLineAsync(payload).ConfigureAwait(false);

            string? responseLine = await reader.ReadLineAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(responseLine))
            {
                return BlockerResponse.Fail("Respuesta vacía del servicio de bloqueo.");
            }

            return JsonSerializer.Deserialize<BlockerResponse>(responseLine)
                   ?? BlockerResponse.Fail("No se pudo interpretar la respuesta del servicio.");
        }
        catch (System.TimeoutException)
        {
            return BlockerResponse.Fail("El servicio de bloqueo no respondió a tiempo. Autorízalo en Ajustes.");
        }
        catch (Exception ex)
        {
            return BlockerResponse.Fail($"Error de comunicación con el servicio: {ex.Message}");
        }
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
