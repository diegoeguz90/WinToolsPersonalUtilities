using CleanWin.Core.Models;

namespace CleanWin.Core.Security;

/// <summary>
/// Central security guard that prevents scanning or deleting protected user/system paths
/// and enforces user-defined exclusion lists on Windows 11.
/// </summary>
public sealed class PathGuard
{
    private readonly string _homeDirectory;

    /// <summary>
    /// Default protected relative paths under the user's profile directory.
    /// </summary>
    public static readonly string[] DefaultProtectedHomeSubpaths =
    [
        "Documents",
        "Desktop",
        "Pictures",
        "OneDrive",
        ".ssh",
        ".gnupg",
        @"AppData\Local\Microsoft\Credentials",
        @"AppData\Roaming\Microsoft\Protect"
    ];

    /// <summary>
    /// System-critical prefixes that must never be modified.
    /// </summary>
    public static readonly string[] SystemProtectedPrefixes =
    [
        @"C:\Windows\System32",
        @"C:\Windows\SysWOW64",
        @"C:\Windows\WinSxS",
        @"C:\Windows\Boot",
        @"C:\Windows\servicing",
        @"C:\Program Files\WindowsApps",
        @"C:\Recovery",
        @"C:\System Volume Information"
    ];

    public PathGuard(string? homeDirectory = null)
    {
        var rawHome = homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _homeDirectory = NormalizePath(rawHome);
    }

    public string HomeDirectory => _homeDirectory;

    /// <summary>
    /// Normalizes a Windows path by expanding environment variables, resolving relative segments,
    /// and resolving symlinks/junctions when the target exists.
    /// </summary>
    public static string NormalizePath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return string.Empty;

        string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
        if (expanded.StartsWith("~\\", StringComparison.Ordinal) || expanded.StartsWith("~/", StringComparison.Ordinal) || expanded == "~")
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            expanded = expanded.Length == 1
                ? home
                : Path.Combine(home, expanded[2..]);
        }

        string full;
        try
        {
            full = Path.GetFullPath(expanded);
        }
        catch
        {
            return expanded;
        }

        // Resolve symlink / junction if it exists
        try
        {
            if (File.Exists(full))
            {
                var info = new FileInfo(full);
                var target = info.ResolveLinkTarget(returnFinalTarget: true);
                if (target is not null)
                    full = Path.GetFullPath(target.FullName);
            }
            else if (Directory.Exists(full))
            {
                var info = new DirectoryInfo(full);
                var target = info.ResolveLinkTarget(returnFinalTarget: true);
                if (target is not null)
                    full = Path.GetFullPath(target.FullName);
            }
        }
        catch
        {
            // Ignore permission/access errors during link resolution
        }

        string root = Path.GetPathRoot(full) ?? string.Empty;
        if (!string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return full;
    }

    /// <summary>
    /// Returns true if candidate equals root or is located inside root (case-insensitive on Windows).
    /// </summary>
    public static bool IsPathInsideOrEqual(string candidate, string root)
    {
        string normCandidate = NormalizePath(candidate);
        string normRoot = NormalizePath(root);

        if (string.IsNullOrEmpty(normCandidate) || string.IsNullOrEmpty(normRoot))
            return false;

        if (string.Equals(normCandidate, normRoot, StringComparison.OrdinalIgnoreCase))
            return true;

        string prefix = normRoot.EndsWith(Path.DirectorySeparatorChar)
            ? normRoot
            : normRoot + Path.DirectorySeparatorChar;

        return normCandidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns true if the path belongs to a system-critical or default-protected user directory
    /// (unless explicitly authorized in config.ExplicitlyAllowedProtectedPaths).
    /// </summary>
    public bool IsProtected(string path, ScanConfig? config = null)
    {
        config ??= ScanConfig.Default;
        string normPath = NormalizePath(path);

        if (normPath.Contains(@"\$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (string sysRoot in SystemProtectedPrefixes)
        {
            if (IsPathInsideOrEqual(normPath, sysRoot))
                return true;
        }

        foreach (string allowed in config.ExplicitlyAllowedProtectedPaths)
        {
            if (IsPathInsideOrEqual(normPath, allowed))
                return false;
        }

        foreach (string subpath in DefaultProtectedHomeSubpaths)
        {
            string protectedRoot = NormalizePath(Path.Combine(_homeDirectory, subpath));
            if (IsPathInsideOrEqual(normPath, protectedRoot))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Returns true if the path matches any user-configured exclusion.
    /// </summary>
    public bool IsExcluded(string path, ScanConfig config)
    {
        string normPath = NormalizePath(path);
        return config.ExcludedPaths.Any(excluded => IsPathInsideOrEqual(normPath, excluded));
    }

    /// <summary>
    /// Returns true if the path is safe to scan and list.
    /// </summary>
    public bool CanScan(string path, ScanConfig config) =>
        !IsProtected(path, config) && !IsExcluded(path, config);

    /// <summary>
    /// Returns true if the path is safe to delete or send to the Recycle Bin.
    /// </summary>
    public bool CanDelete(string path, ScanConfig config)
    {
        string normPath = NormalizePath(path);
        if (string.IsNullOrEmpty(normPath))
            return false;

        string root = Path.GetPathRoot(normPath) ?? string.Empty;
        if (string.Equals(normPath, root, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normPath, _homeDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return CanScan(normPath, config);
    }
}
