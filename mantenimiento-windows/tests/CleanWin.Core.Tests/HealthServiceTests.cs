using CleanWin.Core.Services;

namespace CleanWin.Core.Tests;

public sealed class HealthServiceTests : IDisposable
{
    private readonly string _tempStartup;

    public HealthServiceTests()
    {
        _tempStartup = Path.Combine(Path.GetTempPath(), $"CleanWinHealthTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempStartup);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempStartup))
            Directory.Delete(_tempStartup, recursive: true);
    }

    [Fact]
    public async Task ListStartupItems_DetectsStartupFolderEntries()
    {
        string shortcut = Path.Combine(_tempStartup, "SampleTool.lnk");
        await File.WriteAllTextAsync(shortcut, "dummy");

        var health = new HealthService(startupFolder: _tempStartup, includeRegistry: false);
        var items = health.ListStartupItems();

        var item = Assert.Single(items);
        Assert.Equal("SampleTool", item.Name);
    }
}
