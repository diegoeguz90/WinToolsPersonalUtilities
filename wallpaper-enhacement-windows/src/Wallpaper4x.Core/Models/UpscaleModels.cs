using System;
using System.Collections.Generic;
using System.Linq;
using ComputeSharp;
using Wallpaper4x.Core.Native;

namespace Wallpaper4x.Core.Models;

public enum UpscaleFactor
{
    X1 = 1,
    X2 = 2,
    X3 = 3,
    X4 = 4
}

public enum UpscaleEngineMode
{
    AiDirectML,
    DirectX12Gpu
}

public static class UpscaleEngineModeExtensions
{
    public static string DisplayName(this UpscaleEngineMode mode) => mode switch
    {
        UpscaleEngineMode.AiDirectML => "AI DirectML GPU (ONNX)",
        UpscaleEngineMode.DirectX12Gpu => "DirectX 12 GPU Fast (CAS + Lanczos)",
        _ => mode.ToString()
    };

    public static string ShortName(this UpscaleEngineMode mode) => mode switch
    {
        UpscaleEngineMode.AiDirectML => "AI DirectML (RTX/GPU)",
        UpscaleEngineMode.DirectX12Gpu => "DX12 GPU (Zero-Dep)",
        _ => mode.ToString()
    };
}

public enum DenoiseLevel
{
    None = 0,
    Low = 1,
    Medium = 2,
    High = 3
}

public static class DenoiseLevelExtensions
{
    public static string Label(this DenoiseLevel level) => level switch
    {
        DenoiseLevel.None => "Off",
        DenoiseLevel.Low => "Low",
        DenoiseLevel.Medium => "Medium",
        DenoiseLevel.High => "High",
        _ => level.ToString()
    };

    public static float Strength(this DenoiseLevel level) => level switch
    {
        DenoiseLevel.None => 0.0f,
        DenoiseLevel.Low => 0.028f,
        DenoiseLevel.Medium => 0.052f,
        DenoiseLevel.High => 0.085f,
        _ => 0.0f
    };
}

public enum BokehMode
{
    Off,
    AiSubject,
    Radial,
    TiltShift
}

public static class BokehModeExtensions
{
    public static string DisplayName(this BokehMode mode) => mode switch
    {
        BokehMode.Off => "Off",
        BokehMode.AiSubject => "AI Subject Bokeh",
        BokehMode.Radial => "Radial Focus",
        BokehMode.TiltShift => "Tilt-Shift",
        _ => mode.ToString()
    };
}

public sealed class FilterSettings : IEquatable<FilterSettings>
{
    public DenoiseLevel Denoise { get; set; } = DenoiseLevel.Low;
    public float Sharpness { get; set; } = 0.55f;          // 0.0 ... 1.5 (DX12 CAS)
    public float Clarity { get; set; } = 0.20f;            // 0.0 ... 1.0 (Edge Unsharp Clarity)
    public float Vibrance { get; set; } = 0.10f;           // -0.5 ... 0.8
    public float Contrast { get; set; } = 1.02f;           // 0.8 ... 1.3
    public float Warmth { get; set; } = 0.0f;              // -1.0 ... 1.0
    public float Vignette { get; set; } = 0.0f;            // 0.0 ... 1.0
    public float AntiBandingGrain { get; set; } = 0.015f; // 0.0 ... 0.15

    // Bokeh parameters
    public BokehMode BokehMode { get; set; } = BokehMode.Off;
    public float BokehRadius { get; set; } = 18.0f;        // 2 ... 45
    public float BokehRingAmount { get; set; } = 0.18f;    // 0 ... 1.0
    public float BokehSoftness { get; set; } = 1.0f;       // 0 ... 5.0
    public float FocusPointX { get; set; } = 0.5f;         // Normalized 0...1
    public float FocusPointY { get; set; } = 0.5f;         // Normalized 0...1
    public float FocusRadius { get; set; } = 0.28f;        // Normalized 0.05...0.75

    public FilterSettings Clone() => (FilterSettings)MemberwiseClone();

    public bool Equals(FilterSettings? other)
    {
        if (other is null) return false;
        return Denoise == other.Denoise &&
               Math.Abs(Sharpness - other.Sharpness) < 1e-4f &&
               Math.Abs(Clarity - other.Clarity) < 1e-4f &&
               Math.Abs(Vibrance - other.Vibrance) < 1e-4f &&
               Math.Abs(Contrast - other.Contrast) < 1e-4f &&
               Math.Abs(Warmth - other.Warmth) < 1e-4f &&
               Math.Abs(Vignette - other.Vignette) < 1e-4f &&
               Math.Abs(AntiBandingGrain - other.AntiBandingGrain) < 1e-4f &&
               BokehMode == other.BokehMode &&
               Math.Abs(BokehRadius - other.BokehRadius) < 1e-4f &&
               Math.Abs(BokehRingAmount - other.BokehRingAmount) < 1e-4f &&
               Math.Abs(BokehSoftness - other.BokehSoftness) < 1e-4f &&
               Math.Abs(FocusPointX - other.FocusPointX) < 1e-4f &&
               Math.Abs(FocusPointY - other.FocusPointY) < 1e-4f &&
               Math.Abs(FocusRadius - other.FocusRadius) < 1e-4f;
    }

    public override bool Equals(object? obj) => Equals(obj as FilterSettings);
    public override int GetHashCode() => HashCode.Combine(Denoise, Sharpness, Clarity, Vibrance, Contrast, BokehMode, BokehRadius);
}

public enum WallpaperFitMode
{
    OriginalScaled,
    FillCrop,
    BokehAmbientPad,
    FitContain
}

public static class WallpaperFitModeExtensions
{
    public static string DisplayName(this WallpaperFitMode mode) => mode switch
    {
        WallpaperFitMode.OriginalScaled => "Original Aspect (Raw Scale)",
        WallpaperFitMode.FillCrop => "Fill Screen (Smart Crop)",
        WallpaperFitMode.BokehAmbientPad => "Bokeh Ambient Pad (No Crop)",
        WallpaperFitMode.FitContain => "Fit Inside (Letterbox)",
        _ => mode.ToString()
    };
}

public sealed record DisplayTarget(
    string Id,
    string Name,
    int Width,
    int Height,
    bool IsConnectedScreen,
    string? MonitorDevicePath = null)
{
    public string ResolutionLabel => $"{Width} × {Height}";
    public string DisplayLabel => $"{Name} ({ResolutionLabel})";

    public static List<DisplayTarget> DetectTargets()
    {
        var targets = new List<DisplayTarget>();
        var monitors = WindowsDisplayInterop.GetConnectedMonitors();

        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            targets.Add(new DisplayTarget(
                Id: $"screen-{i}-{m.Width}x{m.Height}",
                Name: m.FriendlyName,
                Width: m.Width,
                Height: m.Height,
                IsConnectedScreen: true,
                MonitorDevicePath: m.DevicePath));
        }

        var presets = new List<DisplayTarget>
        {
            new("preset-4k", "4K UHD (16:9)", 3840, 2160, false),
            new("preset-qhd", "QHD 1440p (16:9)", 2560, 1440, false),
            new("preset-uw", "Ultrawide QHD (21:9)", 3440, 1440, false),
            new("preset-5k", "5K Studio (16:9)", 5120, 2880, false),
            new("preset-6k", "6K Pro XDR", 6016, 3384, false)
        };

        foreach (var preset in presets)
        {
            if (!targets.Any(t => t.Width == preset.Width && t.Height == preset.Height))
                targets.Add(preset);
        }

        return targets;
    }
}

public enum ExportFormat
{
    Png,
    Tiff,
    Jpeg,
    Bmp
}

public static class ExportFormatExtensions
{
    public static string DisplayName(this ExportFormat fmt) => fmt switch
    {
        ExportFormat.Png => "PNG (Lossless)",
        ExportFormat.Tiff => "TIFF (Lossless 16-bit)",
        ExportFormat.Jpeg => "JPEG (Max Quality 98%)",
        ExportFormat.Bmp => "BMP (Uncompressed)",
        _ => fmt.ToString()
    };

    public static string FileExtension(this ExportFormat fmt) => fmt switch
    {
        ExportFormat.Png => "png",
        ExportFormat.Tiff => "tiff",
        ExportFormat.Jpeg => "jpg",
        ExportFormat.Bmp => "bmp",
        _ => "png"
    };
}

public enum ColorSpaceOption
{
    DisplayP3,
    SRgb
}

public static class ColorSpaceOptionExtensions
{
    public static string DisplayName(this ColorSpaceOption option) => option switch
    {
        ColorSpaceOption.DisplayP3 => "Display P3 (Wide Gamut)",
        ColorSpaceOption.SRgb => "sRGB (Standard)",
        _ => option.ToString()
    };
}

public sealed record HardwareCapabilities(
    string GpuName,
    ulong DedicatedVideoMemoryMB,
    bool IsHardwareAccelerated,
    bool DirectMLAvailable)
{
    public static HardwareCapabilities Current()
    {
        try
        {
            var device = GraphicsDevice.GetDefault();
            return new HardwareCapabilities(
                GpuName: device.Name,
                DedicatedVideoMemoryMB: device.DedicatedMemorySize / (1024 * 1024),
                IsHardwareAccelerated: device.IsHardwareAccelerated,
                DirectMLAvailable: device.IsHardwareAccelerated);
        }
        catch
        {
            return new HardwareCapabilities(
                GpuName: "WARP / CPU Fallback",
                DedicatedVideoMemoryMB: 2048,
                IsHardwareAccelerated: false,
                DirectMLAvailable: false);
        }
    }
}
