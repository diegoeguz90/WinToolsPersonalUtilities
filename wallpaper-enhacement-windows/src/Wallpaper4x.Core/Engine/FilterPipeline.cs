using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ComputeSharp;
using Wallpaper4x.Core.Models;

namespace Wallpaper4x.Core.Engine;

public sealed class FilterPipeline
{
    private readonly DirectXImageEngine _dx = DirectXImageEngine.Shared;

    public ReadWriteTexture2D<float4> PreCleanSource(ReadWriteTexture2D<float4> source, DenoiseLevel denoise)
    {
        if (denoise == DenoiseLevel.None)
        {
            var copy = _dx.Device.AllocateReadWriteTexture2D<float4>(source.Width, source.Height);
            _dx.Device.For(source.Width, source.Height, new CopyFloat4TextureShader(source, copy));
            return copy;
        }

        float threshold = denoise == DenoiseLevel.High ? 0.065f : (denoise == DenoiseLevel.Medium ? 0.045f : 0.03f);
        using var despeckled = _dx.Despeckle(source, threshold);
        return _dx.BilateralDenoise(despeckled, denoise.Strength() * 0.85f);
    }

    public ReadWriteTexture2D<float4> ApplyFilters(ReadWriteTexture2D<float4> input, FilterSettings settings)
    {
        ReadWriteTexture2D<float4> current = _dx.Device.AllocateReadWriteTexture2D<float4>(input.Width, input.Height);
        _dx.Device.For(input.Width, input.Height, new CopyFloat4TextureShader(input, current));

        // 1. Post-upscale Despeckle + Edge-preserving Bilateral Denoise (matches macOS FilterPipeline)
        if (settings.Denoise != DenoiseLevel.None)
        {
            float threshold = settings.Denoise == DenoiseLevel.High ? 0.055f : (settings.Denoise == DenoiseLevel.Medium ? 0.038f : 0.025f);
            var desp = _dx.Despeckle(current, threshold);
            current.Dispose();
            current = _dx.BilateralDenoise(desp, settings.Denoise.Strength() * 0.65f);
            desp.Dispose();
        }

        // 2. Optical Bokeh Depth-of-Field (runs before Clarity & CAS, matching macOS)
        if (settings.BokehMode != BokehMode.Off && settings.BokehRadius > 0.5f)
        {
            ReadWriteTexture2D<float>? mask = null;
            int modeInt = settings.BokehMode switch
            {
                BokehMode.AiSubject => 1,
                BokehMode.Radial => 2,
                BokehMode.TiltShift => 3,
                _ => 0
            };

            if (settings.BokehMode == BokehMode.AiSubject)
                mask = OnnxSubjectSegmenter.Shared.GenerateSubjectMask(current);

            try
            {
                var next = _dx.ApplyBokeh(
                    current,
                    mask,
                    modeInt,
                    settings.BokehRadius,
                    settings.BokehRingAmount,
                    settings.BokehSoftness,
                    settings.FocusPointX,
                    settings.FocusPointY,
                    settings.FocusRadius);
                current.Dispose();
                current = next;
            }
            finally
            {
                mask?.Dispose();
            }
        }

        // 3. Clarity + Tone & Color
        if (settings.Clarity > 0.001f ||
            Math.Abs(settings.Vibrance) > 0.001f ||
            Math.Abs(settings.Contrast - 1.0f) > 0.001f ||
            Math.Abs(settings.Warmth) > 0.001f ||
            settings.Vignette > 0.001f)
        {
            var next = _dx.ApplyToneAndClarity(
                current,
                settings.Clarity,
                settings.Vibrance,
                settings.Contrast,
                settings.Warmth,
                settings.Vignette);
            current.Dispose();
            current = next;
        }

        // 4. DirectX 12 Contrast-Adaptive Sharpening (CAS)
        if (settings.Sharpness > 0.005f)
        {
            var next = _dx.ContrastAdaptiveSharpen(current, settings.Sharpness);
            current.Dispose();
            current = next;
        }

        // 5. Anti-Banding Film Grain
        if (settings.AntiBandingGrain > 0.001f)
        {
            var next = _dx.ApplyAntiBandingGrain(current, settings.AntiBandingGrain);
            current.Dispose();
            current = next;
        }

        return current;
    }

    public ReadWriteTexture2D<float4> FitForWallpaper(
        ReadWriteTexture2D<float4> input,
        DisplayTarget target,
        WallpaperFitMode fitMode)
    {
        return fitMode switch
        {
            WallpaperFitMode.OriginalScaled => CloneTexture(input),
            WallpaperFitMode.FillCrop => _dx.FitCropOrContain(input, target.Width, target.Height, isContain: false),
            WallpaperFitMode.FitContain => _dx.FitCropOrContain(input, target.Width, target.Height, isContain: true),
            WallpaperFitMode.BokehAmbientPad => _dx.FitBokehAmbientPad(input, target.Width, target.Height),
            _ => CloneTexture(input)
        };
    }

    private ReadWriteTexture2D<float4> CloneTexture(ReadWriteTexture2D<float4> src)
    {
        var dst = _dx.Device.AllocateReadWriteTexture2D<float4>(src.Width, src.Height);
        _dx.Device.For(src.Width, src.Height, new CopyFloat4TextureShader(src, dst));
        return dst;
    }

    public static (Rgba32[] Pixels, int Width, int Height) LoadImageRgba32(string path)
    {
        var bitmap = new BitmapImage();
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = fs;
            bitmap.EndInit();
            bitmap.Freeze();
        }

        var formatted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int w = formatted.PixelWidth;
        int h = formatted.PixelHeight;
        int stride = w * 4;
        var bgra = new byte[h * stride];
        formatted.CopyPixels(bgra, stride, 0);

        var rgba = new Rgba32[w * h];
        for (int i = 0; i < rgba.Length; i++)
        {
            int idx = i * 4;
            rgba[i] = new Rgba32(bgra[idx + 2], bgra[idx + 1], bgra[idx], bgra[idx + 3]);
        }
        return (rgba, w, h);
    }

    public static BitmapSource ToBitmapSource(Rgba32[] pixels, int width, int height)
    {
        var bgra = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            int idx = i * 4;
            bgra[idx] = pixels[i].B;
            bgra[idx + 1] = pixels[i].G;
            bgra[idx + 2] = pixels[i].R;
            bgra[idx + 3] = pixels[i].A;
        }

        var wb = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, width, height), bgra, width * 4, 0);
        wb.Freeze();
        return wb;
    }

    public static void SaveImage(
        Rgba32[] pixels,
        int width,
        int height,
        string outputPath,
        ExportFormat format,
        ColorSpaceOption colorSpace)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var bmp = ToBitmapSource(pixels, width, height);
        BitmapEncoder encoder = format switch
        {
            ExportFormat.Png => new PngBitmapEncoder(),
            ExportFormat.Tiff => new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw },
            ExportFormat.Jpeg => new JpegBitmapEncoder { QualityLevel = 98 },
            ExportFormat.Bmp => new BmpBitmapEncoder(),
            _ => new PngBitmapEncoder()
        };

        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
        encoder.Save(fs);
    }
}
