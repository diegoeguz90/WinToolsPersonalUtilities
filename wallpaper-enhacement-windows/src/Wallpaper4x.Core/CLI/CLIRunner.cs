using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Wallpaper4x.Core.Engine;
using Wallpaper4x.Core.Models;
using Wallpaper4x.Core.Native;

namespace Wallpaper4x.Core.CLI;

public static class CLIRunner
{
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Contains("--help") || args.Contains("-h"))
        {
            PrintUsage();
            return 0;
        }

        string? inputPath = GetValue(args, "--input") ?? GetValue(args, "-i");
        if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
        {
            Console.Error.WriteLine("Error: --input <path> is required and must exist in --cli mode.");
            PrintUsage();
            return 1;
        }

        string? outputPath = GetValue(args, "--output") ?? GetValue(args, "-o");
        int scaleInt = int.TryParse(GetValue(args, "--scale"), out var sv) ? sv : 4;
        var scaleFactor = scaleInt switch
        {
            1 => UpscaleFactor.X1,
            2 => UpscaleFactor.X2,
            3 => UpscaleFactor.X3,
            _ => UpscaleFactor.X4
        };

        string engineArg = (GetValue(args, "--engine") ?? "auto").ToLowerInvariant();
        string? modelArg = GetValue(args, "--model");

        var filters = new FilterSettings();
        if (GetValue(args, "--denoise")?.ToLowerInvariant() is string d)
        {
            filters.Denoise = d switch
            {
                "off" or "none" => DenoiseLevel.None,
                "low" => DenoiseLevel.Low,
                "medium" or "med" => DenoiseLevel.Medium,
                "high" => DenoiseLevel.High,
                _ => filters.Denoise
            };
        }

        if (float.TryParse(GetValue(args, "--sharpness"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sharp))
            filters.Sharpness = sharp;
        if (float.TryParse(GetValue(args, "--clarity"), NumberStyles.Float, CultureInfo.InvariantCulture, out var clar))
            filters.Clarity = clar;

        if (GetValue(args, "--bokeh")?.ToLowerInvariant() is string b)
        {
            filters.BokehMode = b switch
            {
                "off" => BokehMode.Off,
                "ai" or "aisubject" => BokehMode.AiSubject,
                "radial" => BokehMode.Radial,
                "tilt" or "tiltshift" => BokehMode.TiltShift,
                _ => filters.BokehMode
            };
        }

        if (float.TryParse(GetValue(args, "--bokeh-radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out var br))
            filters.BokehRadius = br;

        string fitArg = (GetValue(args, "--fit") ?? "original").ToLowerInvariant();
        var fitMode = fitArg switch
        {
            "fill" or "crop" => WallpaperFitMode.FillCrop,
            "ambient" or "bokehpad" or "pad" => WallpaperFitMode.BokehAmbientPad,
            "contain" or "fit" => WallpaperFitMode.FitContain,
            _ => WallpaperFitMode.OriginalScaled
        };

        DisplayTarget target;
        if (int.TryParse(GetValue(args, "--width"), out var cw) &&
            int.TryParse(GetValue(args, "--height"), out var ch) &&
            cw > 0 && ch > 0)
        {
            target = new DisplayTarget("cli-custom", "CLI Custom", cw, ch, false);
        }
        else
        {
            target = DisplayTarget.DetectTargets().FirstOrDefault()
                     ?? new DisplayTarget("4k", "4K UHD", 3840, 2160, false);
        }

        string formatArg = (GetValue(args, "--format") ?? "png").ToLowerInvariant();
        var exportFormat = formatArg switch
        {
            "tiff" or "tif" => ExportFormat.Tiff,
            "jpg" or "jpeg" => ExportFormat.Jpeg,
            "bmp" => ExportFormat.Bmp,
            _ => ExportFormat.Png
        };

        bool setWallpaper = args.Contains("--set-wallpaper");

        var mgr = OnnxModelManager.Shared;
        if (!string.IsNullOrWhiteSpace(modelArg))
            mgr.ActiveModelId = modelArg;

        string? onnxPath = mgr.GetActiveSuperResModelPath();
        UpscaleEngineMode engineMode;
        if (engineArg is "dx12" or "gpu" or "metal")
        {
            engineMode = UpscaleEngineMode.DirectX12Gpu;
        }
        else if (engineArg is "ai" or "directml" or "onnx")
        {
            if (onnxPath is null)
            {
                Console.Error.WriteLine($"Error: Requested AI DirectML engine, but model '{mgr.ActiveModelId}' is not installed in {mgr.ModelsDirectory}");
                return 2;
            }
            engineMode = UpscaleEngineMode.AiDirectML;
        }
        else
        {
            engineMode = onnxPath is not null ? UpscaleEngineMode.AiDirectML : UpscaleEngineMode.DirectX12Gpu;
        }

        var hw = HardwareCapabilities.Current();
        Console.WriteLine($"Wallpaper4x Windows CLI | GPU: {hw.GpuName} ({hw.DedicatedVideoMemoryMB} MB VRAM)");
        Console.WriteLine($"Engine: {engineMode.DisplayName()} | Scale: {(int)scaleFactor}x | Fit: {fitMode.DisplayName()}");

        var (pixels, srcW, srcH) = FilterPipeline.LoadImageRgba32(inputPath);
        var processor = new WallpaperProcessor();
        var result = await processor.ProcessAsync(
            pixels,
            srcW,
            srcH,
            scaleFactor,
            engineMode,
            onnxPath,
            filters,
            target,
            fitMode,
            progress: (pct, msg) => Console.WriteLine($"[{pct * 100:0}%] {msg}"));

        string finalOut = outputPath ?? Path.Combine(
            Path.GetDirectoryName(inputPath) ?? ".",
            $"{Path.GetFileNameWithoutExtension(inputPath)}_4x.{exportFormat.FileExtension()}");

        FilterPipeline.SaveImage(result.Pixels, result.Width, result.Height, finalOut, exportFormat, ColorSpaceOption.DisplayP3);
        Console.WriteLine($"Saved: {finalOut} ({result.Width}x{result.Height}) in {result.ElapsedSeconds:F2}s");

        if (setWallpaper)
        {
            bool ok = WindowsDisplayInterop.SetDesktopWallpaper(finalOut);
            Console.WriteLine(ok ? "Desktop wallpaper updated." : "Warning: Failed to update desktop wallpaper.");
        }

        return 0;
    }

    private static string? GetValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
Wallpaper4x (Windows Native DirectX 12 + DirectML) — Headless CLI

Usage:
  Wallpaper4x.exe --cli --input <path> [options]

Options:
  --input, -i <path>       Input image path (PNG, JPEG, TIFF, BMP)
  --output, -o <path>      Output image path (default: <input>_4x.<ext>)
  --scale <1|2|3|4>        Upscale factor (default: 4)
  --engine <auto|ai|dx12>  Engine: ai (DirectML ONNX) or dx12 (HLSL Lanczos+CAS)
  --model <id>             ONNX model ID (realesrgan-x4v3, realesrgan-x4plus, custom)
  --denoise <off|low|med|high>  Pre-upscale despeckle + bilateral denoise (default: low)
  --sharpness <0..1.5>     DirectX 12 CAS sharpness (default: 0.55)
  --clarity <0..1.0>       Local edge clarity (default: 0.20)
  --bokeh <off|ai|radial|tilt>  Optical Bokeh mode (default: off)
  --bokeh-radius <2..45>   Bokeh blur radius (default: 18)
  --fit <original|fill|ambient|contain>  Wallpaper aspect fitting (default: original)
  --width <px>             Target width for wallpaper fit
  --height <px>            Target height for wallpaper fit
  --format <png|tiff|jpg|bmp>  Export format (default: png)
  --set-wallpaper          Apply exported image as Windows desktop wallpaper
  --help, -h               Show this help message
""");
    }
}
