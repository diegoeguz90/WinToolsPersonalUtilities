using CleanWin.Core.Models;
using CleanWin.Core.Security;

namespace CleanWin.Core.Tests;

public sealed class PathGuardTests : IDisposable
{
    private readonly string _tempHome;
    private readonly PathGuard _guard;

    public PathGuardTests()
    {
        _tempHome = Path.Combine(Path.GetTempPath(), $"CleanWinGuardTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempHome);
        _guard = new PathGuard(_tempHome);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempHome))
            Directory.Delete(_tempHome, recursive: true);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts")]
    [InlineData(@"C:\Windows\WinSxS\Manifests")]
    [InlineData(@"C:\Program Files\WindowsApps\App")]
    [InlineData(@"C:\$Recycle.Bin\S-1-5-21")]
    public void SystemCriticalPaths_AreAlwaysProtected(string path)
    {
        Assert.True(_guard.IsProtected(path));
        Assert.False(_guard.CanScan(path, ScanConfig.Default));
        Assert.False(_guard.CanDelete(path, ScanConfig.Default));
    }

    [Theory]
    [InlineData("Documents")]
    [InlineData(@"Documents\Work\report.docx")]
    [InlineData("Desktop")]
    [InlineData("OneDrive")]
    [InlineData(".ssh")]
    [InlineData(@"AppData\Local\Microsoft\Credentials")]
    public void DefaultUserProtectedSubpaths_AreBlockedByDefault(string relativePath)
    {
        string full = Path.Combine(_tempHome, relativePath);
        Assert.True(_guard.IsProtected(full));
        Assert.False(_guard.CanDelete(full, ScanConfig.Default));
    }

    [Fact]
    public void ExplicitlyAllowedProtectedPath_CanBeScannedAndDeleted()
    {
        string docsSub = Path.Combine(_tempHome, "Documents", "TempScratch");
        var config = new ScanConfig
        {
            ExplicitlyAllowedProtectedPaths = [docsSub]
        };

        Assert.False(_guard.IsProtected(docsSub, config));
        Assert.True(_guard.CanDelete(docsSub, config));
    }

    [Fact]
    public void CanDelete_RejectsHomeDirectoryAndDriveRoot()
    {
        Assert.False(_guard.CanDelete(_tempHome, ScanConfig.Default));
        Assert.False(_guard.CanDelete(@"C:\", ScanConfig.Default));
    }

    [Fact]
    public void ExcludedPath_IsBlockedFromScanAndDelete()
    {
        string cacheDir = Path.Combine(_tempHome, "AppData", "Local", "Temp", "KeepMe");
        var config = new ScanConfig
        {
            ExcludedPaths = [cacheDir]
        };

        Assert.True(_guard.IsExcluded(cacheDir, config));
        Assert.False(_guard.CanScan(cacheDir, config));
        Assert.False(_guard.CanDelete(cacheDir, config));
    }
}
