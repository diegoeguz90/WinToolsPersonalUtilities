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

    /// <summary>
    /// Packs R, G, B bytes into Win32 COLORREF uint format (0x00BBGGRR).
    /// </summary>
    public static uint PackColorRef(byte r, byte g, byte b) =>
        ((uint)b << 16) | ((uint)g << 8) | r;

    public static int MapDwmBackdrop(WindowBackdropMode mode) => mode switch
    {
        WindowBackdropMode.Mica => 2,
        WindowBackdropMode.Acrylic => 3,
        WindowBackdropMode.MicaAlt => 4,
        _ => 0
    };

    public static bool IsLightTint(TintMode tint, bool systemIsLight) => tint switch
    {
        TintMode.Light => true,
        TintMode.Dark => false,
        _ => systemIsLight
    };

    public static uint ComputeActiveBorderColor(TintMode tint, bool systemIsLight)
    {
        return IsLightTint(tint, systemIsLight)
            ? PackColorRef(45, 115, 210)
            : PackColorRef(110, 185, 255);
    }

    public static uint ComputeTaskbarTintColorRef(TintMode tint, bool systemIsLight)
    {
        return IsLightTint(tint, systemIsLight)
            ? PackColorRef(242, 244, 248)
            : PackColorRef(22, 24, 28);
    }

    public static uint ComputeTaskbarTextColorRef(TintMode tint, bool systemIsLight)
    {
        return IsLightTint(tint, systemIsLight)
            ? PackColorRef(24, 26, 30)
            : PackColorRef(240, 244, 248);
    }

    public static uint BlendColorRef(uint baseColorRef, uint tintColorRef, double tintWeight)
    {
        var w = Math.Clamp(tintWeight, 0.0, 1.0);
        var r1 = baseColorRef & 0xFF;
        var g1 = (baseColorRef >> 8) & 0xFF;
        var b1 = (baseColorRef >> 16) & 0xFF;

        var r2 = tintColorRef & 0xFF;
        var g2 = (tintColorRef >> 8) & 0xFF;
        var b2 = (tintColorRef >> 16) & 0xFF;

        var r = (byte)Math.Round(r1 * (1.0 - w) + r2 * w);
        var g = (byte)Math.Round(g1 * (1.0 - w) + g2 * w);
        var b = (byte)Math.Round(b1 * (1.0 - w) + b2 * w);
        return PackColorRef(r, g, b);
    }

    public static uint ComputeHarmonizedCaptionColor(
        uint? wallpaperColorRef,
        TintMode tint,
        int opacityPercent,
        bool systemIsLight)
    {
        var tintColor = ComputeTaskbarTintColorRef(tint, systemIsLight);
        if (!wallpaperColorRef.HasValue)
        {
            return tintColor;
        }

        var weight = Math.Clamp(opacityPercent, 10, 60) / 100.0;
        return BlendColorRef(wallpaperColorRef.Value, tintColor, weight);
    }

    public static bool IsColorDark(uint colorRef)
    {
        var r = colorRef & 0xFF;
        var g = (colorRef >> 8) & 0xFF;
        var b = (colorRef >> 16) & 0xFF;
        var luminance = 0.299 * r + 0.587 * g + 0.114 * b;
        return luminance < 140.0;
    }

    public static byte ComputeDesktopIconsAlpha(int opacityPercent)
    {
        var clamped = Math.Clamp(opacityPercent, 0, 100);
        return (byte)Math.Round(clamped * 255.0 / 100.0);
    }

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
