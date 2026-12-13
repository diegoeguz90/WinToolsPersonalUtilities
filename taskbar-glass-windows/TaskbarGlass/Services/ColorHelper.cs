using TaskbarGlass.Models;
using TaskbarGlass.Native;

namespace TaskbarGlass.Services;

public static class ColorHelper
{
    /// <summary>
    /// Packs A, R, G, B bytes into Win32 ABGR uint format (0xAABBGGRR).
    /// </summary>
    public static uint PackAbgr(byte a, byte r, byte g, byte b) =>
        ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;

    public static AccentState MapAccentState(GlassStyle style) => style switch
    {
        GlassStyle.Acrylic => AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND,
        GlassStyle.Blur => AccentState.ACCENT_ENABLE_BLURBEHIND,
        GlassStyle.Clear => AccentState.ACCENT_ENABLE_TRANSPARENTGRADIENT,
        _ => AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND
    };

    public static byte ComputeWindowAlpha(int transparencyPercent)
    {
        var clamped = Math.Clamp(transparencyPercent, 0, 85);
        return (byte)Math.Round((100 - clamped) * 255.0 / 100.0);
    }

    public static uint ComputeGradientColor(
        GlassStyle style,
        int opacityPercent,
        TintMode tint,
        bool systemIsLight)
    {
        var clamped = Math.Clamp(opacityPercent, 0, 100);
        var alpha = (byte)Math.Round(clamped * 255.0 / 100.0);

        // Windows ACCENT_ENABLE_ACRYLICBLURBEHIND treats alpha == 0 as invalid/opaque.
        if (style == GlassStyle.Acrylic && alpha == 0)
        {
            alpha = 1;
        }

        var useLightTint = tint switch
        {
            TintMode.Light => true,
            TintMode.Dark => false,
            _ => systemIsLight
        };

        var (r, g, b) = useLightTint
            ? ((byte)242, (byte)244, (byte)248)
            : ((byte)22, (byte)24, (byte)28);

        return PackAbgr(alpha, r, g, b);
    }
}
