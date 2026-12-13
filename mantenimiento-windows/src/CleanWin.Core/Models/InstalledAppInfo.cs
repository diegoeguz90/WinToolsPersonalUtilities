namespace CleanWin.Core.Models;

/// <summary>
/// Represents an associated leftover folder, file, or shortcut discovered for an installed application.
/// </summary>
public sealed class AssociatedAppItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Kind { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public bool IsSelected { get; set; } = true;
}

/// <summary>
/// Metadata and leftover footprint of an installed Windows application.
/// </summary>
public sealed class InstalledAppInfo
{
    public string Name { get; init; } = string.Empty;
    public string? Publisher { get; init; }
    public string? Version { get; init; }
    public string? InstallLocation { get; init; }
    public string? UninstallString { get; init; }
    public string? QuietUninstallString { get; init; }
    public string? RegistryKeyPath { get; init; }
    public string? ExecutableName { get; init; }
    public long AppSizeBytes { get; init; }
    public bool RequiresAdminPrivileges { get; init; }
    public List<AssociatedAppItem> AssociatedItems { get; init; } = [];

    public long SelectedAssociatedBytes => AssociatedItems.Where(i => i.IsSelected).Sum(i => i.SizeBytes);
    public long TotalReclaimableBytes => AppSizeBytes + SelectedAssociatedBytes;
}
