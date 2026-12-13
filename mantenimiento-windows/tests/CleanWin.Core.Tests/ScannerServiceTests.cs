using CleanWin.Core.Models;
using CleanWin.Core.Services;

namespace CleanWin.Core.Tests;

public sealed class ScannerServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _localAppData;
    private readonly string _roamingAppData;

    public ScannerServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"CleanWinScanTests_{Guid.NewGuid():N}");
        _localAppData = Path.Combine(_tempRoot, "AppData", "Local");
        _roamingAppData = Path.Combine(_tempRoot, "AppData", "Roaming");

        Directory.CreateDirectory(Path.Combine(_localAppData, "Temp"));
        Directory.CreateDirectory(Path.Combine(_localAppData, "CrashDumps"));
        Directory.CreateDirectory(Path.Combine(_tempRoot, "Downloads"));
        Directory.CreateDirectory(_roamingAppData);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public async Task ScanAsync_FindsFilesAndRespectsSensitiveDefaults()
    {
        string crashFile = Path.Combine(_localAppData, "CrashDumps", "dump.dmp");
        await File.WriteAllBytesAsync(crashFile, new byte[4096]);

        string downloadFile = Path.Combine(_tempRoot, "Downloads", "installer.exe");
        await File.WriteAllBytesAsync(downloadFile, new byte[8192]);

        var scanner = new ScannerService(
            homeDirectory: _tempRoot,
            localAppData: _localAppData,
            roamingAppData: _roamingAppData,
            windowsDirectory: Path.Combine(_tempRoot, "Win"),
            programFiles: Path.Combine(_tempRoot, "PF"),
            includeSystemPaths: false);

        var config = new ScanConfig
        {
            EnabledCategories = [ScanCategory.UserCaches, ScanCategory.Downloads]
        };

        var results = await scanner.ScanAsync(config);

        var cachesNode = results.FirstOrDefault(r => r.Category == ScanCategory.UserCaches);
        var downloadsNode = results.FirstOrDefault(r => r.Category == ScanCategory.Downloads);

        Assert.NotNull(cachesNode);
        Assert.True(cachesNode!.SizeBytes >= 4096);
        Assert.True(cachesNode.IsSelected);

        Assert.NotNull(downloadsNode);
        Assert.True(downloadsNode!.SizeBytes >= 8192);
        Assert.False(downloadsNode.IsSelected); // Sensitive category unchecked by default
    }

    [Fact]
    public async Task ScanAsync_LargeFiles_AreUncheckedByDefault()
    {
        string bigFile = Path.Combine(_localAppData, "CrashDumps", "huge.dmp");
        await File.WriteAllBytesAsync(bigFile, new byte[2 * 1024 * 1024]); // 2 MB

        var scanner = new ScannerService(
            homeDirectory: _tempRoot,
            localAppData: _localAppData,
            roamingAppData: _roamingAppData,
            includeSystemPaths: false);

        var config = new ScanConfig
        {
            EnabledCategories = [ScanCategory.UserCaches],
            LargeFileThresholdMB = 1
        };

        var results = await scanner.ScanAsync(config);
        var cachesNode = Assert.Single(results);
        Assert.False(cachesNode.IsSelected);
        Assert.Equal(0, cachesNode.SelectedBytes);
    }
}
