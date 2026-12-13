using CleanWin.Core.Models;
using CleanWin.Core.Services;

namespace CleanWin.Core.Tests;

public sealed class UninstallerServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _local;
    private readonly string _roaming;
    private readonly string _programData;

    public UninstallerServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"CleanWinUninstTests_{Guid.NewGuid():N}");
        _local = Path.Combine(_tempRoot, "AppData", "Local");
        _roaming = Path.Combine(_tempRoot, "AppData", "Roaming");
        _programData = Path.Combine(_tempRoot, "ProgramData");

        Directory.CreateDirectory(Path.Combine(_local, "Programs", "MyTestApp"));
        Directory.CreateDirectory(Path.Combine(_roaming, "MyTestApp"));
        Directory.CreateDirectory(_programData);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public async Task InspectAndUninstall_FindsAndRemovesLeftovers()
    {
        string appDir = Path.Combine(_local, "Programs", "MyTestApp");
        string roamingDir = Path.Combine(_roaming, "MyTestApp");
        await File.WriteAllBytesAsync(Path.Combine(appDir, "app.exe"), new byte[2048]);
        await File.WriteAllBytesAsync(Path.Combine(roamingDir, "config.json"), new byte[512]);

        var service = new UninstallerService(
            homeDirectory: _tempRoot,
            localAppData: _local,
            roamingAppData: _roaming,
            programData: _programData,
            includeRegistry: false);

        var apps = service.ListApplications();
        var app = Assert.Single(apps);
        var inspected = service.InspectApp(app);

        Assert.Equal(2048, inspected.AppSizeBytes);
        Assert.Single(inspected.AssociatedItems);

        var result = await service.UninstallAsync(inspected, permanently: true);
        Assert.Equal(2, result.DeletedCount);
        Assert.False(Directory.Exists(appDir));
        Assert.False(Directory.Exists(roamingDir));
    }
}
