using System.Diagnostics;
using CleanWin.Core.Models;
using CleanWin.Core.Security;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace CleanWin.Core.Services;

/// <summary>
/// Inspects installed Windows applications, discovers associated AppData/ProgramData/Shortcut leftovers,
/// and performs clean uninstallation (with UAC elevation when needed).
/// </summary>
public sealed class UninstallerService
{
    private readonly string _homeDirectory;
    private readonly string _localAppData;
    private readonly string _roamingAppData;
    private readonly string _programData;
    private readonly string _startMenuPrograms;
    private readonly bool _includeRegistry;
    private readonly PathGuard _pathGuard;

    private static readonly string[] UninstallRegistryPaths =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    public UninstallerService(
        string? homeDirectory = null,
        string? localAppData = null,
        string? roamingAppData = null,
        string? programData = null,
        bool includeRegistry = true)
    {
        _homeDirectory = PathGuard.NormalizePath(
            homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        _localAppData = PathGuard.NormalizePath(
            localAppData ?? Path.Combine(_homeDirectory, "AppData", "Local"));
        _roamingAppData = PathGuard.NormalizePath(
            roamingAppData ?? Path.Combine(_homeDirectory, "AppData", "Roaming"));
        _programData = PathGuard.NormalizePath(
            programData ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        _startMenuPrograms = PathGuard.NormalizePath(
            Path.Combine(_roamingAppData, "Microsoft", "Windows", "Start Menu", "Programs"));
        _includeRegistry = includeRegistry;
        _pathGuard = new PathGuard(_homeDirectory);
    }

    public List<InstalledAppInfo> ListApplications()
    {
        var apps = new Dictionary<string, InstalledAppInfo>(StringComparer.OrdinalIgnoreCase);

        if (_includeRegistry)
        {
            ReadUninstallKeys(Registry.LocalMachine, "HKEY_LOCAL_MACHINE", isSystem: true, apps);
            ReadUninstallKeys(Registry.CurrentUser, "HKEY_CURRENT_USER", isSystem: false, apps);
        }

        // Also include portable/user apps in %LOCALAPPDATA%\Programs
        string userPrograms = Path.Combine(_localAppData, "Programs");
        if (Directory.Exists(userPrograms))
        {
            try
            {
                foreach (string dir in Directory.GetDirectories(userPrograms))
                {
                    string name = Path.GetFileName(dir);
                    if (string.IsNullOrWhiteSpace(name) || apps.ContainsKey(name)) continue;

                    apps[name] = new InstalledAppInfo
                    {
                        Name = name,
                        InstallLocation = dir,
                        RequiresAdminPrivileges = false
                    };
                }
            }
            catch
            {
                // Ignore inaccessible folders
            }
        }

        return apps.Values
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadUninstallKeys(
        RegistryKey root,
        string rootName,
        bool isSystem,
        Dictionary<string, InstalledAppInfo> target)
    {
        foreach (string subPath in UninstallRegistryPaths)
        {
            try
            {
                using var baseKey = root.OpenSubKey(subPath);
                if (baseKey is null) continue;

                foreach (string keyName in baseKey.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = baseKey.OpenSubKey(keyName);
                        if (appKey is null) continue;

                        if (appKey.GetValue("SystemComponent") is int sysComp && sysComp == 1)
                            continue;
                        if (appKey.GetValue("ParentKeyName") is not null)
                            continue;

                        string? displayName = appKey.GetValue("DisplayName") as string;
                        if (string.IsNullOrWhiteSpace(displayName))
                            continue;

                        string? installLocation = CleanPath(appKey.GetValue("InstallLocation") as string);
                        string? uninstallString = appKey.GetValue("UninstallString") as string;
                        string? quietUninstall = appKey.GetValue("QuietUninstallString") as string;
                        string? publisher = appKey.GetValue("Publisher") as string;
                        string? version = appKey.GetValue("DisplayVersion") as string;
                        string? displayIcon = CleanPath(appKey.GetValue("DisplayIcon") as string);

                        if (string.IsNullOrWhiteSpace(installLocation) && !string.IsNullOrWhiteSpace(displayIcon))
                        {
                            string? dir = Path.GetDirectoryName(displayIcon);
                            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                                installLocation = dir;
                        }

                        string? exeName = !string.IsNullOrWhiteSpace(displayIcon) && displayIcon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                            ? Path.GetFileNameWithoutExtension(displayIcon)
                            : null;

                        long estimatedSizeBytes = 0;
                        if (appKey.GetValue("EstimatedSize") is int kb && kb > 0)
                            estimatedSizeBytes = kb * 1024L;

                        if (!target.ContainsKey(displayName))
                        {
                            target[displayName] = new InstalledAppInfo
                            {
                                Name = displayName.Trim(),
                                Publisher = publisher?.Trim(),
                                Version = version?.Trim(),
                                InstallLocation = installLocation,
                                UninstallString = uninstallString,
                                QuietUninstallString = quietUninstall,
                                RegistryKeyPath = $@"{rootName}\{subPath}\{keyName}",
                                ExecutableName = exeName,
                                AppSizeBytes = estimatedSizeBytes,
                                RequiresAdminPrivileges = isSystem || IsInProgramFiles(installLocation)
                            };
                        }
                    }
                    catch
                    {
                        // Skip unreadable subkeys
                    }
                }
            }
            catch
            {
                // Skip unreadable hives
            }
        }
    }

    public InstalledAppInfo InspectApp(InstalledAppInfo rawApp)
    {
        long appSize = rawApp.AppSizeBytes;
        if (!string.IsNullOrWhiteSpace(rawApp.InstallLocation) && Directory.Exists(rawApp.InstallLocation))
        {
            long measured = ComputeDirectorySize(rawApp.InstallLocation);
            if (measured > 0)
                appSize = measured;
        }

        var associated = FindAssociatedItems(rawApp.Name, rawApp.Publisher, rawApp.InstallLocation);

        return new InstalledAppInfo
        {
            Name = rawApp.Name,
            Publisher = rawApp.Publisher,
            Version = rawApp.Version,
            InstallLocation = rawApp.InstallLocation,
            UninstallString = rawApp.UninstallString,
            QuietUninstallString = rawApp.QuietUninstallString,
            RegistryKeyPath = rawApp.RegistryKeyPath,
            ExecutableName = rawApp.ExecutableName,
            AppSizeBytes = appSize,
            RequiresAdminPrivileges = rawApp.RequiresAdminPrivileges,
            AssociatedItems = associated
        };
    }

    public List<AssociatedAppItem> FindAssociatedItems(string appName, string? publisher = null, string? installLocation = null)
    {
        var searchRoots = new (string Kind, string Dir)[]
        {
            ("AppData (Roaming)", _roamingAppData),
            ("AppData (Local)", _localAppData),
            ("ProgramData", _programData),
            ("Temp", Path.Combine(_localAppData, "Temp")),
            ("Menú Inicio", _startMenuPrograms)
        };

        var tokens = new List<string>();
        if (!string.IsNullOrWhiteSpace(appName) && appName.Trim().Length >= 3)
            tokens.Add(appName.Trim().ToLowerInvariant());

        string? shortName = appName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(shortName) && shortName.Length >= 4)
            tokens.Add(shortName.ToLowerInvariant());

        if (!string.IsNullOrWhiteSpace(publisher) && publisher.Trim().Length >= 4 &&
            !publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Add(publisher.Trim().ToLowerInvariant());
        }

        tokens = tokens.Distinct().ToList();
        if (tokens.Count == 0) return [];

        string? normInstall = string.IsNullOrWhiteSpace(installLocation) ? null : PathGuard.NormalizePath(installLocation);
        var found = new List<AssociatedAppItem>();

        foreach (var (kind, dir) in searchRoots)
        {
            if (!Directory.Exists(dir)) continue;

            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", new EnumerationOptions
                {
                    IgnoreInaccessible = true
                });
            }
            catch
            {
                continue;
            }

            foreach (var entry in entries)
            {
                if (!_pathGuard.CanScan(entry.FullName, ScanConfig.Default))
                    continue;

                if (normInstall is not null && PathGuard.IsPathInsideOrEqual(entry.FullName, normInstall))
                    continue;

                string lower = entry.Name.ToLowerInvariant();
                if (!tokens.Any(t => lower.Contains(t, StringComparison.Ordinal)))
                    continue;

                long size = (entry.Attributes & FileAttributes.Directory) != 0
                    ? ComputeDirectorySize(entry.FullName)
                    : (entry is FileInfo fi ? SafeFileLength(fi) : 0);

                found.Add(new AssociatedAppItem
                {
                    Kind = kind,
                    Path = entry.FullName,
                    SizeBytes = size,
                    IsSelected = true
                });
            }
        }

        return found.OrderByDescending(i => i.SizeBytes).ToList();
    }

    public Task<CleanResult> UninstallAsync(InstalledAppInfo app, bool permanently, CancellationToken ct = default)
    {
        return Task.Run(() => UninstallSync(app, permanently, ct), ct);
    }

    private CleanResult UninstallSync(InstalledAppInfo app, bool permanently, CancellationToken ct)
    {
        TerminateRunningInstances(app);

        int deletedCount = 0;
        long freedBytes = 0;
        var failures = new List<CleanFailure>();
        bool hadPermissionFailure = false;
        var adminQueue = new List<(string Path, long SizeBytes)>();

        // 1. Delete selected associated leftovers
        foreach (var item in app.AssociatedItems.Where(i => i.IsSelected))
        {
            ct.ThrowIfCancellationRequested();
            if (!_pathGuard.CanDelete(item.Path, ScanConfig.Default))
            {
                failures.Add(new CleanFailure(item.Path, "Ruta protegida por PathGuard"));
                continue;
            }

            if (!File.Exists(item.Path) && !Directory.Exists(item.Path))
                continue;

            try
            {
                DeletePath(item.Path, permanently);
                deletedCount++;
                freedBytes += item.SizeBytes;
            }
            catch (Exception ex)
            {
                if (PermissionService.IsPermissionError(ex))
                    adminQueue.Add((item.Path, item.SizeBytes));
                else
                    failures.Add(new CleanFailure(item.Path, ex.Message));
            }
        }

        // 2. Run native quiet uninstaller if present, or delete InstallLocation
        if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
        {
            if (_pathGuard.CanDelete(app.InstallLocation, ScanConfig.Default))
            {
                try
                {
                    DeletePath(app.InstallLocation, permanently);
                    deletedCount++;
                    freedBytes += app.AppSizeBytes;
                }
                catch (Exception ex)
                {
                    if (PermissionService.IsPermissionError(ex))
                        adminQueue.Add((app.InstallLocation, app.AppSizeBytes));
                    else
                        failures.Add(new CleanFailure(app.InstallLocation, ex.Message));
                }
            }
            else
            {
                failures.Add(new CleanFailure(app.InstallLocation, "Ruta protegida por PathGuard"));
            }
        }

        // 3. Batch UAC elevation for any paths that required administrator privileges
        if (adminQueue.Count > 0)
        {
            var (ok, error) = RemoveWithElevation(adminQueue.Select(q => q.Path).ToList());
            if (ok)
            {
                deletedCount += adminQueue.Count;
                freedBytes += adminQueue.Sum(q => q.SizeBytes);
            }
            else
            {
                hadPermissionFailure = true;
                foreach (var q in adminQueue)
                    failures.Add(new CleanFailure(q.Path, error ?? "Permisos de administrador denegados"));
            }
        }

        return new CleanResult(deletedCount, freedBytes, failures, hadPermissionFailure);
    }

    private static void TerminateRunningInstances(InstalledAppInfo app)
    {
        if (string.IsNullOrWhiteSpace(app.ExecutableName)) return;
        try
        {
            foreach (var proc in Process.GetProcessesByName(app.ExecutableName))
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.CloseMainWindow();
                        if (!proc.WaitForExit(1500))
                            proc.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Ignore process access errors
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
            // Ignore enumeration errors
        }
    }

    private static void DeletePath(string path, bool permanently)
    {
        bool isDir = Directory.Exists(path);
        if (permanently)
        {
            if (isDir) Directory.Delete(path, recursive: true);
            else File.Delete(path);
        }
        else
        {
            if (isDir) FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            else FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
    }

    private static (bool Ok, string? Error) RemoveWithElevation(List<string> paths)
    {
        try
        {
            var commands = paths.Select(p =>
            {
                string escaped = p.Replace("'", "''");
                return $"if (Test-Path -LiteralPath '{escaped}') {{ Remove-Item -LiteralPath '{escaped}' -Recurse -Force }}";
            });
            string script = string.Join("; ", commands);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{script.Replace("\"", "\\\"")}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var process = Process.Start(psi);
            if (process is null) return (false, "No se pudo iniciar el proceso elevado.");
            process.WaitForExit();
            return process.ExitCode == 0
                ? (true, null)
                : (false, $"El proceso elevado finalizó con código {process.ExitCode}.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static bool IsInProgramFiles(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return (!string.IsNullOrEmpty(pf) && PathGuard.IsPathInsideOrEqual(path, pf)) ||
               (!string.IsNullOrEmpty(pf86) && PathGuard.IsPathInsideOrEqual(path, pf86));
    }

    private static string? CleanPath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string cleaned = raw.Trim().Trim('"');
        int commaIdx = cleaned.IndexOf(',');
        if (commaIdx > 0 && cleaned.Contains(".exe", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned[..commaIdx];
        return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
    }

    private static long ComputeDirectorySize(string path)
    {
        long total = 0;
        try
        {
            var opts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", opts))
            {
                total += SafeFileLength(file);
            }
        }
        catch
        {
            // Ignore inaccessible paths
        }
        return total;
    }

    private static long SafeFileLength(FileInfo fi)
    {
        try { return fi.Length; } catch { return 0; }
    }
}
