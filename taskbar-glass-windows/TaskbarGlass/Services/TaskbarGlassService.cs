using TaskbarGlass.Models;
using TaskbarGlass.Native;

namespace TaskbarGlass.Services;

public sealed class TaskbarGlassService
{
    public const uint DwmColorDefault = 0xFFFFFFFF;
    public const int DwmBackdropAuto = 0;

    private readonly ITaskbarNativeApi _nativeApi;
    private readonly HashSet<nint> _modifiedBackdropWindows = new();
    private WindowBackdropMode _lastWindowBackdrop = WindowBackdropMode.Off;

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

        var systemIsLight = _nativeApi.IsSystemLightTheme();
        var applied = ApplyTaskbars(settings, systemIsLight);
        ApplyDesktopIcons(settings.DesktopIconsOpacityPercent);
        ApplyWindowBackdrops(settings, systemIsLight);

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

        var desktopIcons = _nativeApi.FindDesktopIconsWindow();
        if (desktopIcons != nint.Zero)
        {
            _nativeApi.SetWindowOpacity(desktopIcons, 255);
        }

        ClearWindowBackdrops();
        _lastWindowBackdrop = WindowBackdropMode.Off;

        return restored;
    }

    private int ApplyTaskbars(GlassSettings settings, bool systemIsLight)
    {
        var handles = _nativeApi.FindTaskbarWindows();
        if (handles.Count == 0)
        {
            return 0;
        }

        var accentState = ColorHelper.MapAccentState(settings.Style);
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

    private void ApplyDesktopIcons(int opacityPercent)
    {
        var desktopIcons = _nativeApi.FindDesktopIconsWindow();
        if (desktopIcons != nint.Zero)
        {
            var alpha = ColorHelper.ComputeDesktopIconsAlpha(opacityPercent);
            _nativeApi.SetWindowOpacity(desktopIcons, alpha);
        }
    }

    private void ApplyWindowBackdrops(GlassSettings settings, bool systemIsLight)
    {
        if (_lastWindowBackdrop != settings.WindowBackdrop)
        {
            ClearWindowBackdrops();
            _lastWindowBackdrop = settings.WindowBackdrop;
        }

        if (settings.WindowBackdrop == WindowBackdropMode.Off)
        {
            return;
        }

        var isTaskbarTone = settings.WindowBackdrop == WindowBackdropMode.Acrylic;
        var backdropType = isTaskbarTone ? DwmBackdropAuto : ColorHelper.MapDwmBackdrop(settings.WindowBackdrop);
        var wallpaperSample = isTaskbarTone ? _nativeApi.GetTaskbarWallpaperSampleColorRef() : null;
        var captionColor = isTaskbarTone
            ? ColorHelper.ComputeHarmonizedCaptionColor(wallpaperSample, settings.Tint, settings.OpacityPercent, systemIsLight)
            : DwmColorDefault;
        var isDark = isTaskbarTone ? ColorHelper.IsColorDark(captionColor) : !ColorHelper.IsLightTint(settings.Tint, systemIsLight);
        var textColor = isTaskbarTone
            ? (isDark ? ColorHelper.PackColorRef(245, 248, 255) : ColorHelper.PackColorRef(20, 24, 30))
            : DwmColorDefault;

        foreach (var hwnd in _nativeApi.FindEligibleAppWindows())
        {
            var backdropOk = _nativeApi.SetWindowBackdrop(hwnd, backdropType);
            var captionOk = false;
            if (isTaskbarTone)
            {
                captionOk = _nativeApi.SetWindowCaptionColor(hwnd, captionColor);
                _nativeApi.SetWindowTextColor(hwnd, textColor);
                _nativeApi.SetWindowImmersiveDarkMode(hwnd, isDark);
            }
            else
            {
                _nativeApi.SetWindowCaptionColor(hwnd, DwmColorDefault);
                _nativeApi.SetWindowTextColor(hwnd, DwmColorDefault);
            }

            if (backdropOk || captionOk)
            {
                _modifiedBackdropWindows.Add(hwnd);
            }
        }
    }

    private void ClearWindowBackdrops()
    {
        if (_modifiedBackdropWindows.Count == 0)
        {
            return;
        }

        foreach (var hwnd in _modifiedBackdropWindows)
        {
            _nativeApi.SetWindowBackdrop(hwnd, DwmBackdropAuto);
            _nativeApi.SetWindowCaptionColor(hwnd, DwmColorDefault);
            _nativeApi.SetWindowTextColor(hwnd, DwmColorDefault);
        }
        _modifiedBackdropWindows.Clear();
    }
}
