using System.IO;
using SmartNotch.Managers;
using Xunit;

namespace SmartNotch.Tests;

public sealed class ManagersTests : IDisposable
{
    private readonly string _tempDir;

    public ManagersTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SmartNotchManagers_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void TimerManager_CountsDownAndFiresCompletion()
    {
        using var timer = new TimerManager();
        bool completed = false;
        timer.TimerCompleted += () => completed = true;

        timer.StartSeconds(2);
        Assert.True(timer.IsRunning);
        Assert.Equal("00:02", timer.FormattedRemaining);

        timer.StepTick();
        Assert.Equal(1, timer.RemainingSeconds);
        Assert.False(completed);

        timer.StepTick();
        Assert.Equal(0, timer.RemainingSeconds);
        Assert.False(timer.IsRunning);
        Assert.True(timer.IsFinished);
        Assert.True(completed);

        timer.Reset();
        Assert.False(timer.IsFinished);
        Assert.Equal(0, timer.TotalSeconds);
    }

    [Fact]
    public void ShelfManager_AddsDeduplicatesAndRemovesFiles()
    {
        string shelfDir = Path.Combine(_tempDir, "shelf");
        string sourceFile = Path.Combine(_tempDir, "nota.txt");
        File.WriteAllText(sourceFile, "hola mundo");

        var shelf = new ShelfManager(shelfDir);
        shelf.AddPaths([sourceFile]);
        shelf.AddPaths([sourceFile]);

        Assert.Equal(2, shelf.Items.Count);
        Assert.Equal("nota (1).txt", Path.GetFileName(shelf.Items[0].StoredPath));
        Assert.Equal("nota.txt", Path.GetFileName(shelf.Items[1].StoredPath));

        shelf.ClearAll();
        Assert.Empty(shelf.Items);
        Assert.False(shelf.HasItems);

        shelf.AddBytes("web_image.png", [137, 80, 78, 71]);
        Assert.Single(shelf.Items);
        Assert.Equal("web_image.png", shelf.Items[0].FileName);
        Assert.True(File.Exists(shelf.Items[0].StoredPath));
    }

    [Fact]
    public void ClipboardManager_DeduplicatesTextAndMovesLatestToTop()
    {
        using var clipboard = new ClipboardManager();
        clipboard.AddTextEntry("primero");
        clipboard.AddTextEntry("segundo");
        clipboard.AddTextEntry("primero");

        Assert.Equal(2, clipboard.Items.Count);
        Assert.Equal("primero", clipboard.Items[0].Text);
        Assert.Equal("segundo", clipboard.Items[1].Text);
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
