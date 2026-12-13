using CleanWin.Core.Models;
using CleanWin.Core.Security;
using Microsoft.VisualBasic.FileIO;

namespace CleanWin.Core.Services;

public sealed record DryRunSummary(List<FileNode> Targets, bool Permanently)
{
    public int TotalItems => Targets.Count;
    public long TotalBytes => Targets.Sum(t => t.SizeBytes);
    public int SystemCacheCount => Targets.Count(t => t.IsSystemCache);
}

public sealed record CleanFailure(string Path, string Reason);

public sealed record CleanResult(
    int DeletedCount,
    long FreedBytes,
    List<CleanFailure> Failures,
    bool HadPermissionFailure = false);

/// <summary>
/// Executes validated deletion (Windows Recycle Bin by default, or permanent removal).
/// </summary>
public sealed class CleanerService
{
    private readonly PathGuard _pathGuard;

    public CleanerService(string? homeDirectory = null)
    {
        _pathGuard = new PathGuard(homeDirectory);
    }

    public DryRunSummary BuildDryRunSummary(IEnumerable<FileNode> roots, bool permanently)
    {
        var targets = roots.SelectMany(r => r.SelectedTargets()).ToList();
        return new DryRunSummary(targets, permanently);
    }

    public Task<CleanResult> CleanAsync(
        IEnumerable<FileNode> targets,
        bool permanently,
        ScanConfig config,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => CleanSync(targets, permanently, config, cancellationToken), cancellationToken);
    }

    private CleanResult CleanSync(
        IEnumerable<FileNode> targets,
        bool permanently,
        ScanConfig config,
        CancellationToken ct)
    {
        int deletedCount = 0;
        long freedBytes = 0;
        var failures = new List<CleanFailure>();
        bool hadPermissionFailure = false;

        foreach (var target in targets)
        {
            ct.ThrowIfCancellationRequested();

            if (!_pathGuard.CanDelete(target.Path, config))
            {
                failures.Add(new CleanFailure(target.Path, "Ruta protegida o excluida por PathGuard"));
                continue;
            }

            bool isFile = File.Exists(target.Path);
            bool isDir = Directory.Exists(target.Path);
            if (!isFile && !isDir)
                continue;

            try
            {
                if (permanently)
                {
                    if (isDir)
                        Directory.Delete(target.Path, recursive: true);
                    else
                        File.Delete(target.Path);
                }
                else
                {
                    var recycleOption = RecycleOption.SendToRecycleBin;
                    if (isDir)
                        FileSystem.DeleteDirectory(target.Path, UIOption.OnlyErrorDialogs, recycleOption);
                    else
                        FileSystem.DeleteFile(target.Path, UIOption.OnlyErrorDialogs, recycleOption);
                }

                deletedCount++;
                freedBytes += target.SizeBytes;
            }
            catch (Exception ex)
            {
                if (PermissionService.IsPermissionError(ex))
                {
                    hadPermissionFailure = true;
                }
                failures.Add(new CleanFailure(target.Path, ex.Message));
            }
        }

        return new CleanResult(deletedCount, freedBytes, failures, hadPermissionFailure);
    }
}
