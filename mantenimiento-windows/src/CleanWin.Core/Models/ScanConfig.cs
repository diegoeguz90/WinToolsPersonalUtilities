namespace CleanWin.Core.Models;

/// <summary>
/// User-configurable settings for diagnostic scanning and safety rules.
/// </summary>
public sealed record ScanConfig
{
    public HashSet<ScanCategory> EnabledCategories { get; init; } =
        Enum.GetValues<ScanCategory>().ToHashSet();

    public List<string> ExcludedPaths { get; init; } = [];
    public int MinimumAgeDays { get; init; } = 0;
    public int LargeFileThresholdMB { get; init; } = 500;

    /// <summary>
    /// Paths explicitly authorized by the user even if they fall under default-protected directories.
    /// </summary>
    public List<string> ExplicitlyAllowedProtectedPaths { get; init; } = [];

    public List<string> CustomScanPaths { get; init; } = [];

    public long LargeFileThresholdBytes => Math.Max(1, LargeFileThresholdMB) * 1_048_576L;

    public static ScanConfig Default { get; } = new();
}
