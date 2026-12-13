using CleanWin.Core.Models;
using CleanWin.Core.Services;

namespace CleanWin.Core.Tests;

public sealed class CleanerServiceTests : IDisposable
{
    private readonly string _tempHome;

    public CleanerServiceTests()
    {
        _tempHome = Path.Combine(Path.GetTempPath(), $"CleanWinCleanTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempHome);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempHome))
            Directory.Delete(_tempHome, recursive: true);
    }

    [Fact]
    public async Task CleanAsync_DeletesAllowedTarget_AndBlocksProtectedTarget()
    {
        string tempFile = Path.Combine(_tempHome, "AppData", "Local", "Temp", "old.log");
        Directory.CreateDirectory(Path.GetDirectoryName(tempFile)!);
        await File.WriteAllBytesAsync(tempFile, new byte[1024]);

        string protectedFile = Path.Combine(_tempHome, "Documents", "secret.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(protectedFile)!);
        await File.WriteAllBytesAsync(protectedFile, new byte[512]);

        var targets = new List<FileNode>
        {
            new() { Name = "old.log", Path = tempFile, SizeBytes = 1024, Category = ScanCategory.UserCaches, IsSelected = true },
            new() { Name = "secret.txt", Path = protectedFile, SizeBytes = 512, Category = ScanCategory.Downloads, IsSelected = true }
        };

        var cleaner = new CleanerService(_tempHome);
        var result = await cleaner.CleanAsync(targets, permanently: true, ScanConfig.Default);

        Assert.Equal(1, result.DeletedCount);
        Assert.Equal(1024, result.FreedBytes);
        Assert.Single(result.Failures);
        Assert.False(File.Exists(tempFile));
        Assert.True(File.Exists(protectedFile));
    }
}
