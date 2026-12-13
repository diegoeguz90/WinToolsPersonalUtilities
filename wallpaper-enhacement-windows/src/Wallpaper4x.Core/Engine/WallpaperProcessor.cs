using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ComputeSharp;
using Wallpaper4x.Core.Models;
using Wallpaper4x.Core.Native;

namespace Wallpaper4x.Core.Engine;

public sealed record ProcessingResult(
    Rgba32[] Pixels,
    int Width,
    int Height,
    double ElapsedSeconds,
    string EngineUsed);

public sealed class WallpaperProcessor
{
    private readonly DirectXImageEngine _dx = DirectXImageEngine.Shared;
    private readonly FilterPipeline _filterPipeline = new();

    public Task<ProcessingResult> ProcessAsync(
        Rgba32[] sourcePixels,
        int srcW,
        int srcH,
        UpscaleFactor scaleFactor,
        UpscaleEngineMode engineMode,
        string? onnxModelPath,
        FilterSettings filters,
        DisplayTarget displayTarget,
        WallpaperFitMode fitMode,
        Action<double, string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            int targetW = srcW * (int)scaleFactor;
            int targetH = srcH * (int)scaleFactor;
            string engineLabel = engineMode.ShortName();

            using var srcTex = _dx.UploadRgba32(sourcePixels, srcW, srcH);
            using var cleanedTex = filters.Denoise != DenoiseLevel.None
                ? _filterPipeline.PreCleanSource(srcTex, filters.Denoise)
                : _filterPipeline.PreCleanSource(srcTex, DenoiseLevel.None);

            ReadWriteTexture2D<float4> upscaledTex;

            if (scaleFactor == UpscaleFactor.X1)
            {
                upscaledTex = _dx.Device.AllocateReadWriteTexture2D<float4>(srcW, srcH);
                _dx.Device.For(srcW, srcH, new CopyFloat4TextureShader(cleanedTex, upscaledTex));
                engineLabel = "Native 1x + DX12 Filters";
            }
            else if (engineMode == UpscaleEngineMode.AiDirectML)
            {
                if (string.IsNullOrEmpty(onnxModelPath) || !File.Exists(onnxModelPath))
                    throw new InvalidOperationException("No ONNX AI model is installed. Open AI Models to download RealESRGAN.");

                var cleanedFloat4 = _dx.DownloadFloat4(cleanedTex);
                using var upscaler = new OnnxDirectMLUpscaler(onnxModelPath);
                var (aiPixels, aiW, aiH) = upscaler.Upscale(cleanedFloat4, srcW, srcH, progress, cancellationToken);

                using var aiTex = _dx.UploadFloat4(aiPixels, aiW, aiH);
                if (aiW != targetW || aiH != targetH)
                {
                    progress?.Invoke(0.92, $"Supersampling AI output to {(int)scaleFactor}x...");
                    upscaledTex = _dx.ResizeLanczos(aiTex, targetW, targetH);
                }
                else
                {
                    upscaledTex = _dx.Device.AllocateReadWriteTexture2D<float4>(aiW, aiH);
                    _dx.Device.For(aiW, aiH, new CopyFloat4TextureShader(aiTex, upscaledTex));
                }
            }
            else
            {
                progress?.Invoke(0.30, $"Upscaling {(int)scaleFactor}x on DirectX 12 GPU...");
                upscaledTex = _dx.ResizeLanczos(cleanedTex, targetW, targetH);
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Invoke(0.94, "Applying DirectX 12 & Bokeh filters...");
                using var filteredTex = _filterPipeline.ApplyFilters(upscaledTex, filters);

                cancellationToken.ThrowIfCancellationRequested();
                progress?.Invoke(0.98, $"Fitting for {displayTarget.ResolutionLabel}...");
                using var fittedTex = _filterPipeline.FitForWallpaper(filteredTex, displayTarget, fitMode);

                var outPixels = _dx.DownloadRgba32(fittedTex);
                sw.Stop();
                progress?.Invoke(1.0, $"Done in {sw.Elapsed.TotalSeconds:F2}s");

                return new ProcessingResult(
                    outPixels,
                    fittedTex.Width,
                    fittedTex.Height,
                    sw.Elapsed.TotalSeconds,
                    engineLabel);
            }
            finally
            {
                upscaledTex.Dispose();
            }
        }, cancellationToken);
    }

    public (Rgba32[] Pixels, int Width, int Height)? RenderLivePreview(
        Rgba32[] sourcePixels,
        int srcW,
        int srcH,
        FilterSettings filters,
        DisplayTarget displayTarget,
        WallpaperFitMode fitMode,
        int maxDimension = 1000)
    {
        if (srcW <= 0 || srcH <= 0) return null;

        using var srcTex = _dx.UploadRgba32(sourcePixels, srcW, srcH);
        ReadWriteTexture2D<float4> baseTex;
        int longEdge = Math.Max(srcW, srcH);
        if (longEdge > maxDimension)
        {
            float scale = (float)maxDimension / longEdge;
            int pw = Math.Max(1, (int)MathF.Round(srcW * scale));
            int ph = Math.Max(1, (int)MathF.Round(srcH * scale));
            baseTex = _dx.ResizeLanczos(srcTex, pw, ph);
        }
        else
        {
            baseTex = _dx.Device.AllocateReadWriteTexture2D<float4>(srcW, srcH);
            _dx.Device.For(srcW, srcH, new CopyFloat4TextureShader(srcTex, baseTex));
        }

        try
        {
            using var filtered = _filterPipeline.ApplyFilters(baseTex, filters);
            var previewTarget = ScaledPreviewTarget(displayTarget, maxDimension);
            using var fitted = _filterPipeline.FitForWallpaper(filtered, previewTarget, fitMode);
            return (_dx.DownloadRgba32(fitted), fitted.Width, fitted.Height);
        }
        finally
        {
            baseTex.Dispose();
        }
    }

    private static DisplayTarget ScaledPreviewTarget(DisplayTarget target, int maxDimension)
    {
        float longEdge = Math.Max(target.Width, target.Height);
        if (longEdge <= maxDimension) return target;
        float scale = maxDimension / longEdge;
        return target with
        {
            Width = Math.Max(1, (int)MathF.Round(target.Width * scale)),
            Height = Math.Max(1, (int)MathF.Round(target.Height * scale))
        };
    }

    public static bool SetAsWallpaper(Rgba32[] pixels, int width, int height)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var wallpapersDir = Path.Combine(localAppData, "Wallpaper4x", "Wallpapers");
        Directory.CreateDirectory(wallpapersDir);

        var filePath = Path.Combine(wallpapersDir, $"Wallpaper4x_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        FilterPipeline.SaveImage(pixels, width, height, filePath, ExportFormat.Png, ColorSpaceOption.DisplayP3);
        return WindowsDisplayInterop.SetDesktopWallpaper(filePath);
    }
}
