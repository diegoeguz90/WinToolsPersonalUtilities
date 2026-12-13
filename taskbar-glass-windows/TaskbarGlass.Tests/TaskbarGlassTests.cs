using TaskbarGlass.Models;
using TaskbarGlass.Native;
using TaskbarGlass.Services;
using Xunit;

namespace TaskbarGlass.Tests;

public sealed class TaskbarGlassTests
{
    [Fact]
    public void PackAbgr_EncodesChannelsInLittleEndianAbgrOrder()
    {
        var packed = ColorHelper.PackAbgr(0x80, 0x11, 0x22, 0x33);
        Assert.Equal(0x80332211u, packed);
    }

    [Theory]
    [InlineData(GlassStyle.Acrylic, AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND)]
    [InlineData(GlassStyle.Blur, AccentState.ACCENT_ENABLE_BLURBEHIND)]
    [InlineData(GlassStyle.Clear, AccentState.ACCENT_ENABLE_TRANSPARENTGRADIENT)]
    public void MapAccentState_ReturnsExpectedWin32State(GlassStyle style, AccentState expected)
    {
        Assert.Equal(expected, ColorHelper.MapAccentState(style));
    }

    [Fact]
    public void ComputeGradientColor_AcrylicClampsZeroOpacityToNonZeroAlpha()
    {
        var color = ColorHelper.ComputeGradientColor(
            GlassStyle.Acrylic,
            opacityPercent: 0,
            TintMode.Dark,
            systemIsLight: false);

        var alpha = (byte)(color >> 24);
        Assert.Equal((byte)1, alpha);
    }

    [Fact]
    public void ComputeGradientColor_AutoTintFollowsSystemTheme()
    {
        var darkColor = ColorHelper.ComputeGradientColor(GlassStyle.Acrylic, 50, TintMode.Auto, systemIsLight: false);
        var lightColor = ColorHelper.ComputeGradientColor(GlassStyle.Acrylic, 50, TintMode.Auto, systemIsLight: true);

        Assert.NotEqual(darkColor, lightColor);
        // Dark red channel is 22, Light red channel is 242
        Assert.Equal((byte)22, (byte)(darkColor & 0xFF));
        Assert.Equal((byte)242, (byte)(lightColor & 0xFF));
    }

    [Fact]
    public void SettingsStore_RoundTripsAndHandlesMissingOrCorruptFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"TaskbarGlassTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var path = Path.Combine(tempDir, "settings.json");

            // Missing file returns defaults
            var defaults = SettingsStore.Load(path);
            Assert.True(defaults.Enabled);
            Assert.Equal(GlassStyle.Acrylic, defaults.Style);
            Assert.Equal(35, defaults.OpacityPercent);

            // Save & reload
            var custom = new GlassSettings
            {
                Style = GlassStyle.Blur,
                OpacityPercent = 55,
                Tint = TintMode.Light,
                Enabled = false,
                RefreshIntervalMs = 200
            };
            SettingsStore.Save(custom, path);

            var loaded = SettingsStore.Load(path);
            Assert.Equal(GlassStyle.Blur, loaded.Style);
            Assert.Equal(55, loaded.OpacityPercent);
            Assert.Equal(TintMode.Light, loaded.Tint);
            Assert.False(loaded.Enabled);
            Assert.Equal(200, loaded.RefreshIntervalMs);

            // Corrupt file falls back to defaults
            File.WriteAllText(path, "{ invalid json");
            var fallback = SettingsStore.Load(path);
            Assert.Equal(GlassStyle.Acrylic, fallback.Style);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void TaskbarGlassService_AppliesAndRestoresAllTaskbarHandles()
    {
        var fakeApi = new FakeTaskbarNativeApi([new nint(101), new nint(202)], systemIsLight: false);
        var service = new TaskbarGlassService(fakeApi);

        var applied = service.Apply(new GlassSettings
        {
            Enabled = true,
            Style = GlassStyle.Acrylic,
            OpacityPercent = 35,
            Tint = TintMode.Dark
        });

        Assert.Equal(2, applied);
        Assert.Equal(2, fakeApi.Calls.Count);
        Assert.All(fakeApi.Calls, c => Assert.Equal(AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND, c.State));
        Assert.Equal(2, fakeApi.OpacityCalls.Count);
        Assert.All(fakeApi.OpacityCalls, o => Assert.Equal((byte)166, o.Alpha));

        fakeApi.Calls.Clear();
        fakeApi.OpacityCalls.Clear();
        var restored = service.Restore();
        Assert.Equal(2, restored);
        Assert.All(fakeApi.Calls, c =>
        {
            Assert.Equal(AccentState.ACCENT_DISABLED, c.State);
            Assert.Equal(0u, c.Color);
        });
        Assert.All(fakeApi.OpacityCalls, o => Assert.Equal((byte)255, o.Alpha));
    }

    [Fact]
    public void ComputeWindowAlpha_MapsTransparencyPercentAndClamps()
    {
        Assert.Equal((byte)255, ColorHelper.ComputeWindowAlpha(0));
        Assert.Equal((byte)166, ColorHelper.ComputeWindowAlpha(35));
        Assert.Equal((byte)38, ColorHelper.ComputeWindowAlpha(95));
    }

    [Fact]
    public void TaskbarGlassService_WhenDisabled_RestoresInsteadOfApplying()
    {
        var fakeApi = new FakeTaskbarNativeApi([new nint(101)], systemIsLight: true);
        var service = new TaskbarGlassService(fakeApi);

        service.Apply(new GlassSettings { Enabled = false });

        Assert.Single(fakeApi.Calls);
        Assert.Equal(AccentState.ACCENT_DISABLED, fakeApi.Calls[0].State);
        Assert.Single(fakeApi.OpacityCalls);
        Assert.Equal((byte)255, fakeApi.OpacityCalls[0].Alpha);
    }

    private sealed class FakeTaskbarNativeApi(IReadOnlyList<nint> handles, bool systemIsLight) : ITaskbarNativeApi
    {
        public List<(nint Hwnd, AccentState State, uint Color, uint Flags)> Calls { get; } = new();
        public List<(nint Hwnd, byte Alpha)> OpacityCalls { get; } = new();

        public IReadOnlyList<nint> FindTaskbarWindows() => handles;

        public bool SetAccentPolicy(nint hwnd, AccentState state, uint gradientColor, uint accentFlags = 2)
        {
            Calls.Add((hwnd, state, gradientColor, accentFlags));
            return true;
        }

        public bool SetWindowOpacity(nint hwnd, byte alpha)
        {
            OpacityCalls.Add((hwnd, alpha));
            return true;
        }

        public bool IsSystemLightTheme() => systemIsLight;

        public bool IsWindowValid(nint hwnd) => handles.Contains(hwnd);
    }
}
