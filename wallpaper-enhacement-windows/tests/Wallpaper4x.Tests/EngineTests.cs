using System;
using System.IO;
using System.Threading.Tasks;
using ComputeSharp;
using Wallpaper4x.Core.CLI;
using Wallpaper4x.Core.Engine;
using Wallpaper4x.Core.Models;
using Xunit;

namespace Wallpaper4x.Tests;

public class EngineTests
{
    private static (Rgba32[] Pixels, int Width, int Height) CreateSyntheticImage(int w, int h)
    {
        var pixels = new Rgba32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                byte r = (byte)(x * 255 / Math.Max(1, w - 1));
                byte g = (byte)(y * 255 / Math.Max(1, h - 1));
                byte b = (byte)((x + y) * 127 / Math.Max(1, w + h - 2));
                // Add a sharp high-contrast box in the center
                if (x >= w / 4 && x <= 3 * w / 4 && y >= h / 4 && y <= 3 * h / 4)
                {
                    r = 220;
                    g = 180;
                    b = 90;
                }
                pixels[y * w + x] = new Rgba32(r, g, b, 255);
            }
        }
        return (pixels, w, h);
    }

    [Fact]
    public void HardwareCapabilities_DetectsGpu()
    {
        var hw = HardwareCapabilities.Current();
        Assert.False(string.IsNullOrWhiteSpace(hw.GpuName));
    }

    [Fact]
    public void DirectX12_Shaders_ExecuteAndPreserveDimensions()
    {
        var dx = DirectXImageEngine.Shared;
        var (pixels, w, h) = CreateSyntheticImage(64, 48);

        using var src = dx.UploadRgba32(pixels, w, h);
        using var despeckled = dx.Despeckle(src, 0.05f);
        using var denoised = dx.BilateralDenoise(despeckled, 0.03f);
        using var sharpened = dx.ContrastAdaptiveSharpen(denoised, 0.6f);
        using var toned = dx.ApplyToneAndClarity(sharpened, 0.25f, 0.15f, 1.05f, 0.1f, 0.2f);
        using var grained = dx.ApplyAntiBandingGrain(toned, 0.05f);

        var outPixels = dx.DownloadRgba32(grained);
        Assert.Equal(w * h, outPixels.Length);
        Assert.Contains(outPixels, p => p.R > 0 || p.G > 0 || p.B > 0);
    }

    [Fact]
    public void DirectX12_Lanczos4x_UpscalesExactDimensions()
    {
        var dx = DirectXImageEngine.Shared;
        var (pixels, w, h) = CreateSyntheticImage(32, 24);

        using var src = dx.UploadRgba32(pixels, w, h);
        using var up = dx.ResizeLanczos(src, w * 4, h * 4);

        Assert.Equal(128, up.Width);
        Assert.Equal(96, up.Height);
    }

    [Fact]
    public void DirectX12_BokehRadial_RunsCleanly()
    {
        var dx = DirectXImageEngine.Shared;
        var (pixels, w, h) = CreateSyntheticImage(64, 64);

        using var src = dx.UploadRgba32(pixels, w, h);
        using var bokeh = dx.ApplyBokeh(src, null, mode: 2, radius: 12f, ringAmount: 0.2f, softness: 1.0f, focusX: 0.5f, focusY: 0.5f, focusRadius: 0.25f);

        Assert.Equal(64, bokeh.Width);
        Assert.Equal(64, bokeh.Height);
    }

    [Fact]
    public void DirectX12_SmartEraser_InpaintsMaskedRegion()
    {
        var dx = DirectXImageEngine.Shared;
        var (pixels, w, h) = CreateSyntheticImage(64, 64);

        // Paint a bright magenta artifact in the center and mask it
        var mask = new float[w * h];
        for (int y = 26; y < 38; y++)
        {
            for (int x = 26; x < 38; x++)
            {
                pixels[y * w + x] = new Rgba32(255, 0, 255, 255);
                mask[y * w + x] = 1.0f;
            }
        }

        using var src = dx.UploadRgba32(pixels, w, h);
        using var inpainted = DirectXInpainter.Shared.Inpaint(src, mask, w, h);
        var outPixels = dx.DownloadRgba32(inpainted);

        var center = outPixels[32 * w + 32];
        // Center should be filled with surrounding box color (green ~180), not magenta (green 0)
        Assert.True(center.G > 100, $"Expected inpainted green > 100, got {center.G}");
    }

    [Fact]
    public async Task WallpaperProcessor_EndToEnd_DirectX12Gpu_Works()
    {
        var (pixels, w, h) = CreateSyntheticImage(40, 30);
        var processor = new WallpaperProcessor();
        var target = new DisplayTarget("test-hd", "Test HD", 160, 120, false);
        var filters = new FilterSettings
        {
            Denoise = DenoiseLevel.Low,
            Sharpness = 0.6f,
            Clarity = 0.2f,
            BokehMode = BokehMode.TiltShift,
            BokehRadius = 10f
        };

        var result = await processor.ProcessAsync(
            pixels, w, h,
            UpscaleFactor.X4,
            UpscaleEngineMode.DirectX12Gpu,
            onnxModelPath: null,
            filters,
            target,
            WallpaperFitMode.BokehAmbientPad);

        Assert.Equal(160, result.Width);
        Assert.Equal(120, result.Height);
        Assert.Equal(160 * 120, result.Pixels.Length);
    }

    [Fact]
    public void ImageRoundTrip_PreservesChannelOrder()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"w4x_test_{Guid.NewGuid():N}.png");
        try
        {
            var pixels = new[]
            {
                new Rgba32(255, 10, 20, 255),
                new Rgba32(10, 255, 20, 255),
                new Rgba32(10, 20, 255, 255),
                new Rgba32(255, 255, 255, 255)
            };

            FilterPipeline.SaveImage(pixels, 2, 2, tempFile, ExportFormat.Png, ColorSpaceOption.SRgb);
            var (loaded, w, h) = FilterPipeline.LoadImageRgba32(tempFile);

            Assert.Equal(2, w);
            Assert.Equal(2, h);
            Assert.True(loaded[0].R > 240 && loaded[0].B < 30);
            Assert.True(loaded[1].G > 240 && loaded[1].R < 30);
            Assert.True(loaded[2].B > 240 && loaded[2].R < 30);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task CLI_Help_ReturnsZero()
    {
        int code = await CLIRunner.RunAsync(["--cli", "--help"]);
        Assert.Equal(0, code);
    }
}
