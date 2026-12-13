using TaskbarGlass.Models;
using TaskbarGlass.Native;

namespace TaskbarGlass.Services;

public sealed class TaskbarGlassService
{
    private readonly ITaskbarNativeApi _nativeApi;

    public TaskbarGlassService(ITaskbarNativeApi nativeApi)
    {
        _nativeApi = nativeApi ?? throw new ArgumentNullException(nameof(nativeApi));
    }

    public int Apply(GlassSettings settings)
    {
        if (!settings.Enabled)
        {
            return Restore();
        }

        var handles = _nativeApi.FindTaskbarWindows();
        if (handles.Count == 0)
        {
            return 0;
        }

        var accentState = ColorHelper.MapAccentState(settings.Style);
        var systemIsLight = _nativeApi.IsSystemLightTheme();
        var gradientColor = ColorHelper.ComputeGradientColor(
            settings.Style,
            settings.OpacityPercent,
            settings.Tint,
            systemIsLight);
        var windowAlpha = ColorHelper.ComputeWindowAlpha(settings.OpacityPercent);

        var applied = 0;
        foreach (var hwnd in handles)
        {
            var accentOk = _nativeApi.SetAccentPolicy(hwnd, accentState, gradientColor, accentFlags: 2);
            var opacityOk = _nativeApi.SetWindowOpacity(hwnd, windowAlpha);
            if (accentOk || opacityOk)
            {
                applied++;
            }
        }

        return applied;
    }

    public int Restore()
    {
        var handles = _nativeApi.FindTaskbarWindows();
        var restored = 0;
        foreach (var hwnd in handles)
        {
            var opacityOk = _nativeApi.SetWindowOpacity(hwnd, 255);
            var accentOk = _nativeApi.SetAccentPolicy(hwnd, AccentState.ACCENT_DISABLED, 0, accentFlags: 0);
            if (accentOk || opacityOk)
            {
                restored++;
            }
        }

        return restored;
    }
}
