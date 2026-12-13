using CleanWin.Core.Models;
using CleanWin.Core.Security;

namespace CleanWin.Core.Services;

public sealed record ScanProgress(int CompletedCategories, int TotalCategories, string CurrentLabel)
{
    public double Fraction => TotalCategories > 0 ? (double)CompletedCategories / TotalCategories : 0.0;
}

/// <summary>
/// Concurrent Windows 11 filesystem scanner with PathGuard enforcement and age/size filters.
/// </summary>
public sealed class ScannerService
{
    private readonly string _homeDirectory;
    private readonly string _localAppData;
    private readonly string _roamingAppData;
    private readonly string _windowsDirectory;
    private readonly string _programFiles;
    private readonly bool _includeSystemPaths;
    private readonly PathGuard _pathGuard;

    public ScannerService(
        string? homeDirectory = null,
        string? localAppData = null,
        string? roamingAppData = null,
        string? windowsDirectory = null,
        string? programFiles = null,
        bool includeSystemPaths = true)
    {
        _homeDirectory = PathGuard.NormalizePath(
            homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        _localAppData = PathGuard.NormalizePath(
            localAppData ?? Path.Combine(_homeDirectory, "AppData", "Local"));
        _roamingAppData = PathGuard.NormalizePath(
            roamingAppData ?? Path.Combine(_homeDirectory, "AppData", "Roaming"));
        _windowsDirectory = PathGuard.NormalizePath(
            windowsDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        _programFiles = PathGuard.NormalizePath(
            programFiles ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        _includeSystemPaths = includeSystemPaths;
        _pathGuard = new PathGuard(_homeDirectory);
    }

    public async Task<List<FileNode>> ScanAsync(
        ScanConfig config,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var categories = Enum.GetValues<ScanCategory>()
            .Where(c => config.EnabledCategories.Contains(c))
            .ToList();

        int total = categories.Count;
        if (total == 0) return [];

        int completed = 0;
        var results = new List<FileNode>();
        var gate = new object();

        var tasks = categories.Select(async category =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = await Task.Run(() => ScanCategorySync(category, config, cancellationToken), cancellationToken);
            int done = Interlocked.Increment(ref completed);

            if (node is not null && node.Children.Count > 0)
            {
                lock (gate)
                {
                    results.Add(node);
                }
            }

            progress?.Report(new ScanProgress(done, total, node?.Name ?? "Completando..."));
        });

        await Task.WhenAll(tasks);

        return results.OrderByDescending(n => n.SizeBytes).ToList();
    }

    public List<string> RootPathsFor(ScanCategory category, ScanConfig config)
    {
        switch (category)
        {
            case ScanCategory.UserCaches:
                var candidates = new List<string>
                {
                    Path.Combine(_localAppData, "Temp"),
                    Path.Combine(_localAppData, "Microsoft", "Windows", "INetCache"),
                    Path.Combine(_localAppData, "CrashDumps"),
                    Path.Combine(_localAppData, "D3DSCache")
                };
                if (_includeSystemPaths)
                {
                    string envTemp = PathGuard.NormalizePath(Path.GetTempPath());
                    if (!string.IsNullOrEmpty(envTemp))
                        candidates.Insert(0, envTemp);
                }
                return candidates.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            case ScanCategory.AppData:
                return [_roamingAppData, _localAppData];

            case ScanCategory.SystemLogs:
                var logs = new List<string>
                {
                    Path.Combine(_localAppData, "Microsoft", "Windows", "WER")
                };
                if (_includeSystemPaths)
                {
                    logs.Add(Path.Combine(_windowsDirectory, "Temp"));
                    logs.Add(Path.Combine(_windowsDirectory, "Logs"));
                }
                return logs;

            case ScanCategory.Downloads:
                var downloads = new List<string> { Path.Combine(_homeDirectory, "Downloads") };
                downloads.AddRange(config.CustomScanPaths.Select(PathGuard.NormalizePath).Where(p => !string.IsNullOrEmpty(p)));
                return downloads.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            case ScanCategory.InstalledApps:
                var apps = new List<string>
                {
                    Path.Combine(_localAppData, "Programs")
                };
                if (_includeSystemPaths && !string.IsNullOrEmpty(_programFiles))
                {
                    apps.Add(_programFiles);
                }
                return apps;

            case ScanCategory.DevCaches:
                return
                [
                    Path.Combine(_localAppData, "pip", "Cache"),
                    Path.Combine(_localAppData, "uv", "cache"),
                    Path.Combine(_localAppData, "npm-cache"),
                    Path.Combine(_roamingAppData, "npm-cache"),
                    Path.Combine(_homeDirectory, ".nuget", "packages"),
                    Path.Combine(_homeDirectory, ".cargo", "registry", "cache"),
                    Path.Combine(_homeDirectory, ".gradle", "caches"),
                    Path.Combine(_homeDirectory, ".cache", "huggingface"),
                    Path.Combine(_localAppData, "Docker")
                ];

            case ScanCategory.WindowsUpdate:
                if (!_includeSystemPaths) return [];
                return
                [
                    Path.Combine(_windowsDirectory, "SoftwareDistribution", "Download"),
                    Path.Combine(_windowsDirectory, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")
                ];

            default:
                return [];
        }
    }

    private FileNode? ScanCategorySync(ScanCategory category, ScanConfig config, CancellationToken ct)
    {
        var roots = RootPathsFor(category, config);
        var children = new List<FileNode>();

        foreach (string root in roots)
        {
            ct.ThrowIfCancellationRequested();
            if (!_pathGuard.CanScan(root, config)) continue;
            if (!Directory.Exists(root)) continue;

            int maxDepth = category == ScanCategory.InstalledApps ? 0 : 1;
            var items = ScanDirectoryShallowWithSizes(root, category, config, depth: 0, maxDepth: maxDepth, ct);
            children.AddRange(items);
        }

        if (children.Count == 0) return null;

        children = children.OrderByDescending(c => c.SizeBytes).ToList();
        long totalBytes = children.Sum(c => c.SizeBytes);
        bool allSelected = !category.IsSensitive() && children.All(c => c.IsSelected);

        return new FileNode
        {
            Name = category.GetDisplayName(),
            Path = roots.FirstOrDefault() ?? string.Empty,
            SizeBytes = totalBytes,
            IsDirectory = true,
            IsSystemCache = category == ScanCategory.WindowsUpdate,
            Category = category,
            IsSelected = allSelected,
            Children = children
        };
    }

    private List<FileNode> ScanDirectoryShallowWithSizes(
        string path,
        ScanCategory category,
        ScanConfig config,
        int depth,
        int maxDepth,
        CancellationToken ct)
    {
        var nodes = new List<FileNode>();
        var dirInfo = new DirectoryInfo(path);

        IEnumerable<FileSystemInfo> entries;
        try
        {
            entries = dirInfo.EnumerateFileSystemInfos("*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            });
        }
        catch
        {
            return nodes;
        }

        DateTime cutoffDate = DateTime.UtcNow.AddDays(-config.MinimumAgeDays);

        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            string entryPath = entry.FullName;

            if (!_pathGuard.CanScan(entryPath, config))
                continue;

            bool isDir = (entry.Attributes & FileAttributes.Directory) != 0;
            DateTime modDate = entry.LastWriteTimeUtc;

            if (config.MinimumAgeDays > 0 && modDate > cutoffDate)
                continue;

            if (isDir)
            {
                if (depth < maxDepth)
                {
                    var subChildren = ScanDirectoryShallowWithSizes(entryPath, category, config, depth + 1, maxDepth, ct);
                    if (subChildren.Count > 0)
                    {
                        subChildren = subChildren.OrderByDescending(c => c.SizeBytes).ToList();
                        long subTotal = subChildren.Sum(c => c.SizeBytes);
                        bool allSelected = !category.IsSensitive() && subChildren.All(c => c.IsSelected);
                        nodes.Add(new FileNode
                        {
                            Name = entry.Name,
                            Path = entryPath,
                            SizeBytes = subTotal,
                            IsDirectory = true,
                            IsSystemCache = category == ScanCategory.WindowsUpdate,
                            ModifiedDate = modDate,
                            Category = category,
                            IsSelected = allSelected,
                            Children = subChildren
                        });
                        continue;
                    }
                }

                long dirSize = ComputeDirectorySize(entryPath, config, ct);
                if (dirSize <= 0) continue;

                bool defaultSelected = !category.IsSensitive() && dirSize < config.LargeFileThresholdBytes;
                nodes.Add(new FileNode
                {
                    Name = entry.Name,
                    Path = entryPath,
                    SizeBytes = dirSize,
                    IsDirectory = true,
                    IsSystemCache = category == ScanCategory.WindowsUpdate,
                    ModifiedDate = modDate,
                    Category = category,
                    IsSelected = defaultSelected
                });
            }
            else if (entry is FileInfo fi)
            {
                long size = 0;
                try { size = fi.Length; } catch { continue; }
                if (size <= 0) continue;

                bool defaultSelected = !category.IsSensitive() && size < config.LargeFileThresholdBytes;
                nodes.Add(new FileNode
                {
                    Name = fi.Name,
                    Path = entryPath,
                    SizeBytes = size,
                    IsDirectory = false,
                    IsSystemCache = category == ScanCategory.WindowsUpdate,
                    ModifiedDate = modDate,
                    Category = category,
                    IsSelected = defaultSelected
                });
            }
        }

        return nodes;
    }

    public long ComputeDirectorySize(string path, ScanConfig config, CancellationToken ct = default)
    {
        long total = 0;
        try
        {
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", options))
            {
                ct.ThrowIfCancellationRequested();
                if (!_pathGuard.CanScan(file.FullName, config)) continue;
                try { total += file.Length; } catch { }
            }
        }
        catch
        {
            // Ignore inaccessible directories
        }
        return total;
    }
}
