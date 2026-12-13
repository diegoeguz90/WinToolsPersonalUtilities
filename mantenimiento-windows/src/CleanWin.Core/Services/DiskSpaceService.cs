using System.Runtime.InteropServices;
using CleanWin.Core.Models;

namespace CleanWin.Core.Services;

/// <summary>
/// Reads NTFS/Windows system drive capacity and Recycle Bin purgeable size.
/// </summary>
public sealed class DiskSpaceService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    public DiskSpaceInfo CurrentDiskSpace(string? driveRoot = null)
    {
        string targetRoot = driveRoot ?? Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var drive = new DriveInfo(targetRoot);

        long total = drive.TotalSize;
        long available = drive.AvailableFreeSpace;
        long used = Math.Max(0, total - available);
        long purgeable = QueryRecycleBinSize(targetRoot);

        string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Windows" : drive.VolumeLabel;

        return new DiskSpaceInfo(
            DriveName: $"{label} ({drive.Name.TrimEnd('\\')})",
            VolumeLabel: label,
            FileSystem: drive.DriveFormat,
            TotalBytes: total,
            AvailableBytes: available,
            UsedBytes: used,
            PurgeableBytes: purgeable);
    }

    private static long QueryRecycleBinSize(string rootPath)
    {
        try
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            int hr = SHQueryRecycleBin(rootPath, ref info);
            return hr == 0 ? Math.Max(0, info.i64Size) : 0;
        }
        catch
        {
            return 0;
        }
    }
}
