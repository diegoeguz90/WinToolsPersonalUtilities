namespace CleanWin.Core.Models;

/// <summary>
/// Represents NTFS/Windows drive capacity and Recycle Bin purgeable space.
/// </summary>
public sealed record DiskSpaceInfo(
    string DriveName,
    string VolumeLabel,
    string FileSystem,
    long TotalBytes,
    long AvailableBytes,
    long UsedBytes,
    long PurgeableBytes)
{
    public double UsedFraction => TotalBytes > 0 ? Math.Clamp((double)UsedBytes / TotalBytes, 0.0, 1.0) : 0.0;
}
