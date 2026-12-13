using System.Diagnostics;
using CleanWin.Core.Models;
using Microsoft.Win32;

namespace CleanWin.Core.Services;

/// <summary>
/// Inspects Windows 11 startup items and runs quick developer/system maintenance actions.
/// </summary>
public sealed class HealthService
{
    private readonly string _startupFolder;
    private readonly bool _includeRegistry;

    public HealthService(string? startupFolder = null, bool includeRegistry = true)
    {
        _startupFolder = startupFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        _includeRegistry = includeRegistry;
    }

    public List<StartupItem> ListStartupItems()
    {
        var items = new List<StartupItem>();

        if (_includeRegistry)
        {
            ReadRunKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", StartupScope.CurrentUserRun, items);
            ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", StartupScope.LocalMachineRun, items);
        }

        if (!string.IsNullOrWhiteSpace(_startupFolder) && Directory.Exists(_startupFolder))
        {
            try
            {
                foreach (string file in Directory.GetFiles(_startupFolder))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (string.Equals(name, "desktop", StringComparison.OrdinalIgnoreCase)) continue;
                    items.Add(new StartupItem(
                        Name: name,
                        Command: file,
                        Location: _startupFolder,
                        Scope: StartupScope.StartupFolder,
                        IsEnabled: true));
                }
            }
            catch
            {
                // Ignore inaccessible startup folder
            }
        }

        return items
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadRunKey(RegistryKey root, string subKey, StartupScope scope, List<StartupItem> items)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            if (key is null) return;

            foreach (string valueName in key.GetValueNames())
            {
                string? command = key.GetValue(valueName) as string;
                if (string.IsNullOrWhiteSpace(command)) continue;

                items.Add(new StartupItem(
                    Name: valueName,
                    Command: command,
                    Location: $@"{root.Name}\{subKey}",
                    Scope: scope,
                    IsEnabled: true));
            }
        }
        catch
        {
            // Ignore unreadable keys
        }
    }

    public Task<string> RunWingetMaintenanceAsync()
    {
        return Task.Run(() =>
        {
            string? winget = FindOnPath("winget.exe");
            if (winget is null)
                return "winget no está disponible en este sistema.";

            string sourceUpdate = RunCommand(winget, "source update");
            string upgradeList = RunCommand(winget, "upgrade --include-unknown");
            return $"=== winget source update ===\n{sourceUpdate}\n\n=== winget upgrade (disponibles) ===\n{upgradeList}";
        });
    }

    public Task<string> RunDevEnvironmentMaintenanceAsync()
    {
        return Task.Run(() =>
        {
            var logs = new List<string>();

            if (FindOnPath("uv.exe") is string uv)
                logs.Add("=== uv cache clean ===\n" + RunCommand(uv, "cache clean"));

            if (FindOnPath("npm.cmd") is string npm || FindOnPath("npm") is string npm2)
            {
                string npmExe = FindOnPath("npm.cmd") ?? "npm";
                logs.Add("=== npm cache clean --force ===\n" + RunCommand(npmExe, "cache clean --force"));
            }

            if (FindOnPath("dotnet.exe") is string dotnet)
                logs.Add("=== dotnet nuget locals all --clear ===\n" + RunCommand(dotnet, "nuget locals all --clear"));

            if (logs.Count == 0)
                return "No se detectaron ejecutables de uv, npm o dotnet en el PATH.";

            return string.Join("\n\n", logs);
        });
    }

    public Task<string> RunDnsFlushAsync()
    {
        return Task.Run(() =>
        {
            string ipconfig = Path.Combine(Environment.SystemDirectory, "ipconfig.exe");
            return "=== ipconfig /flushdns ===\n" + RunCommand(ipconfig, "/flushdns");
        });
    }

    private static string? FindOnPath(string executableName)
    {
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv)) return null;

        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string full = Path.Combine(dir.Trim(), executableName);
                if (File.Exists(full)) return full;
            }
            catch
            {
                // Ignore invalid PATH entries
            }
        }
        return null;
    }

    private static string RunCommand(string executable, string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process is null) return "No se pudo iniciar el proceso.";

            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();

            var parts = new[] { stdout.Trim(), stderr.Trim() }.Where(s => !string.IsNullOrEmpty(s));
            string combined = string.Join("\n", parts);
            return string.IsNullOrEmpty(combined)
                ? $"Completado (código {process.ExitCode})."
                : combined;
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }
}
