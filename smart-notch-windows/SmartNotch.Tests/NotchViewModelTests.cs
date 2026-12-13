using System.IO;
using SmartNotch.Core;
using Xunit;

namespace SmartNotch.Tests;

public sealed class NotchViewModelTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _settingsPath;

    public NotchViewModelTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SmartNotchTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _settingsPath = Path.Combine(_tempDir, "settings.json");
    }

    [Fact]
    public void SetModuleEnabled_CannotDisableLastRemainingModule()
    {
        using var vm = new NotchViewModel(_settingsPath, Path.Combine(_tempDir, "shelf"));

        foreach (var mod in Enum.GetValues<NotchModuleID>().Where(m => m != NotchModuleID.Music))
        {
            vm.SetModuleEnabled(mod, false);
        }

        Assert.Single(vm.EnabledModules);
        vm.SetModuleEnabled(NotchModuleID.Music, false);
        Assert.Single(vm.EnabledModules);
        Assert.True(vm.IsModuleEnabled(NotchModuleID.Music));
    }

    [Fact]
    public void TogglePin_ExpandsAndCollapsesAndBlocksAutoCollapseWhenPinned()
    {
        using var vm = new NotchViewModel(_settingsPath, Path.Combine(_tempDir, "shelf"));

        vm.TogglePin();
        Assert.True(vm.IsPinned);
        Assert.True(vm.IsExpanded);

        vm.IsHovering = false;
        vm.CollapseIfUnpinned();
        Assert.True(vm.IsExpanded);

        vm.TogglePin();
        Assert.False(vm.IsPinned);
        Assert.False(vm.IsExpanded);
    }

    [Fact]
    public void SettingsPersistence_RestoresHoverDelayAndModules()
    {
        using (var vm = new NotchViewModel(_settingsPath, Path.Combine(_tempDir, "shelf")))
        {
            vm.HoverDelay = 0.35;
            vm.SetModuleEnabled(NotchModuleID.Timer, false);
        }

        using (var reloaded = new NotchViewModel(_settingsPath, Path.Combine(_tempDir, "shelf")))
        {
            Assert.Equal(0.35, reloaded.HoverDelay, precision: 2);
            Assert.False(reloaded.IsModuleEnabled(NotchModuleID.Timer));
            Assert.True(reloaded.IsModuleEnabled(NotchModuleID.Music));
        }
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
        }
    }
}
