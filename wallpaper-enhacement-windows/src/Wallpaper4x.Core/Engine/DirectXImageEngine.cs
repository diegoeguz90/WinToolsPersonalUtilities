using System;
using ComputeSharp;

namespace Wallpaper4x.Core.Engine;

/// <summary>
/// Hardware-accelerated DirectX 12 HLSL Compute Engine using ComputeSharp.
/// Executes all image kernels in GPU VRAM using float4 textures.
/// </summary>
public sealed class DirectXImageEngine
{
    public static DirectXImageEngine Shared { get; } = new();

    public GraphicsDevice Device { get; }

    private DirectXImageEngine()
    {
        Device = GraphicsDevice.GetDefault();
    }

    public ReadWriteTexture2D<float4> UploadRgba32(ReadOnlySpan<Rgba32> pixels, int width, int height)
    {
        using var staging = Device.AllocateReadOnlyTexture2D<Rgba32, float4>(pixels, width, height);
        var gpuTex = Device.AllocateReadWriteTexture2D<float4>(width, height);
        Device.For(width, height, new CopyRgbaToFloat4Shader(staging, gpuTex));
        return gpuTex;
    }

    public Rgba32[] DownloadRgba32(ReadWriteTexture2D<float4> gpuTex)
    {
        int w = gpuTex.Width;
        int h = gpuTex.Height;
        using var outTex = Device.AllocateReadWriteTexture2D<Rgba32, float4>(w, h);
        Device.For(w, h, new CopyFloat4ToRgbaShader(gpuTex, outTex));
        var result = new Rgba32[w * h];
        outTex.CopyTo(result);
        return result;
    }

    public ReadWriteTexture2D<float4> UploadFloat4(ReadOnlySpan<float4> pixels, int width, int height)
    {
        var tex = Device.AllocateReadWriteTexture2D<float4>(width, height);
        tex.CopyFrom(pixels);
        return tex;
    }

    public float4[] DownloadFloat4(ReadWriteTexture2D<float4> gpuTex)
    {
        var result = new float4[gpuTex.Width * gpuTex.Height];
        gpuTex.CopyTo(result);
        return result;
    }

    public ReadWriteTexture2D<float4> Despeckle(ReadWriteTexture2D<float4> input, float threshold)
    {
        var output = Device.AllocateReadWriteTexture2D<float4>(input.Width, input.Height);
        Device.For(input.Width, input.Height, new DespeckleFlatRegionsShader(input, output, threshold));
        return output;
    }

    public ReadWriteTexture2D<float4> BilateralDenoise(ReadWriteTexture2D<float4> input, float strength)
    {
        var output = Device.AllocateReadWriteTexture2D<float4>(input.Width, input.Height);
        Device.For(input.Width, input.Height, new BilateralDenoiseShader(input, output, strength));
        return output;
    }

    public ReadWriteTexture2D<float4> ContrastAdaptiveSharpen(ReadWriteTexture2D<float4> input, float sharpness)
    {
        var output = Device.AllocateReadWriteTexture2D<float4>(input.Width, input.Height);
        Device.For(input.Width, input.Height, new ContrastAdaptiveSharpenShader(input, output, sharpness));
        return output;
    }

    public ReadWriteTexture2D<float4> ResizeLanczos(ReadWriteTexture2D<float4> input, int targetWidth, int targetHeight)
    {
        if (input.Width == targetWidth && input.Height == targetHeight)
        {
            var copy = Device.AllocateReadWriteTexture2D<float4>(targetWidth, targetHeight);
            Device.For(targetWidth, targetHeight, new CopyFloat4TextureShader(input, copy));
            return copy;
        }

        // Separable 2-pass Lanczos-3 on GPU
        using var temp = Device.AllocateReadWriteTexture2D<float4>(targetWidth, input.Height);
        Device.For(targetWidth, input.Height, new LanczosHorizontalShader(input, temp, input.Width, targetWidth));

        var output = Device.AllocateReadWriteTexture2D<float4>(targetWidth, targetHeight);
        Device.For(targetWidth, targetHeight, new LanczosVerticalShader(temp, output, input.Height, targetHeight));
        return output;
    }

    public ReadWriteTexture2D<float4> ApplyToneAndClarity(
        ReadWriteTexture2D<float4> input,
        float clarity,
        float vibrance,
        float contrast,
        float warmth,
        float vignette)
    {
        var output = Device.AllocateReadWriteTexture2D<float4>(input.Width, input.Height);
        Device.For(input.Width, input.Height, new ToneAndClarityShader(
            input, output, input.Width, input.Height,
            clarity, vibrance, contrast, warmth, vignette));
        return output;
    }

    public ReadWriteTexture2D<float4> ApplyAntiBandingGrain(ReadWriteTexture2D<float4> input, float grainAmount)
    {
        var output = Device.AllocateReadWriteTexture2D<float4>(input.Width, input.Height);
        Device.For(input.Width, input.Height, new AntiBandingGrainShader(input, output, grainAmount));
        return output;
    }

    public ReadWriteTexture2D<float4> ApplyBokeh(
        ReadWriteTexture2D<float4> input,
        ReadWriteTexture2D<float>? subjectMask,
        int mode, // 1 = AiSubject, 2 = Radial, 3 = TiltShift
        float radius,
        float ringAmount,
        float softness,
        float focusX,
        float focusY,
        float focusRadius)
    {
        using var dummyMask = subjectMask is null ? Device.AllocateReadWriteTexture2D<float>(1, 1) : null;
        var maskTex = subjectMask ?? dummyMask!;
        bool hasMask = subjectMask is not null;

        // Scale bokeh radius proportionally so 4K/5K/6K upscales match preview blur strength
        float resolutionScale = MathF.Max(1.0f, MathF.Max(input.Width, input.Height) / 1400.0f);
        float scaledRadius = MathF.Min(radius * resolutionScale, 96.0f);

        // Downsample 4x (when large enough) so 96-sample Vogel disk densely covers large radii with zero stipple
        int dsFactor = Math.Min(input.Width, input.Height) >= 400 ? 4 : (Math.Min(input.Width, input.Height) >= 160 ? 2 : 1);
        int dsW = Math.Max(1, input.Width / dsFactor);
        int dsH = Math.Max(1, input.Height / dsFactor);
        float dsRadius = MathF.Max(1.5f, scaledRadius / dsFactor);

        using var dsImg = dsFactor > 1 ? ResizeLanczos(input, dsW, dsH) : null;
        var bokehSrc = dsImg ?? input;

        using var dsBokeh = Device.AllocateReadWriteTexture2D<float4>(dsW, dsH);
        Device.For(dsW, dsH, new DslrBokehDiskShader(
            bokehSrc, maskTex, dsBokeh,
            dsW, dsH,
            maskTex.Width, maskTex.Height,
            hasMask && mode == 1 ? 1 : 0,
            dsRadius, ringAmount));

        using var fullBokeh = dsFactor > 1 ? ResizeLanczos(dsBokeh, input.Width, input.Height) : null;
        var blurredBg = fullBokeh ?? dsBokeh;

        var output = Device.AllocateReadWriteTexture2D<float4>(input.Width, input.Height);
        Device.For(input.Width, input.Height, new BokehCompositeShader(
            input, blurredBg, maskTex, output,
            input.Width, input.Height,
            maskTex.Width, maskTex.Height,
            hasMask ? 1 : 0, mode, softness, focusX, focusY, focusRadius));
        return output;
    }

    public ReadWriteTexture2D<float4> FitCropOrContain(
        ReadWriteTexture2D<float4> input,
        int targetWidth,
        int targetHeight,
        bool isContain)
    {
        float srcAspect = (float)input.Width / input.Height;
        float dstAspect = (float)targetWidth / targetHeight;

        int scaledW, scaledH;
        if (isContain)
        {
            if (srcAspect > dstAspect)
            {
                scaledW = targetWidth;
                scaledH = Math.Max(1, (int)MathF.Round(targetWidth / srcAspect));
            }
            else
            {
                scaledH = targetHeight;
                scaledW = Math.Max(1, (int)MathF.Round(targetHeight * srcAspect));
            }
        }
        else
        {
            if (srcAspect > dstAspect)
            {
                scaledH = targetHeight;
                scaledW = Math.Max(1, (int)MathF.Round(targetHeight * srcAspect));
            }
            else
            {
                scaledW = targetWidth;
                scaledH = Math.Max(1, (int)MathF.Round(targetWidth / srcAspect));
            }
        }

        using var resized = ResizeLanczos(input, scaledW, scaledH);
        var output = Device.AllocateReadWriteTexture2D<float4>(targetWidth, targetHeight);
        int offsetX = (targetWidth - scaledW) / 2;
        int offsetY = (targetHeight - scaledH) / 2;
        Device.For(targetWidth, targetHeight, new CompositeCenteredShader(resized, output, scaledW, scaledH, offsetX, offsetY));
        return output;
    }

    public ReadWriteTexture2D<float4> FitBokehAmbientPad(
        ReadWriteTexture2D<float4> input,
        int targetWidth,
        int targetHeight)
    {
        using var bgFilled = FitCropOrContain(input, targetWidth, targetHeight, isContain: false);
        using var bgBlurred = ApplyBokeh(bgFilled, null, mode: 2, radius: 28f, ringAmount: 0.12f, softness: 1.5f, focusX: 0.5f, focusY: 0.5f, focusRadius: 0.0f);

        float srcAspect = (float)input.Width / input.Height;
        float dstAspect = (float)targetWidth / targetHeight;
        int fgW, fgH;
        if (srcAspect > dstAspect)
        {
            fgW = targetWidth;
            fgH = Math.Max(1, (int)MathF.Round(targetWidth / srcAspect));
        }
        else
        {
            fgH = targetHeight;
            fgW = Math.Max(1, (int)MathF.Round(targetHeight * srcAspect));
        }

        using var fgResized = ResizeLanczos(input, fgW, fgH);
        var output = Device.AllocateReadWriteTexture2D<float4>(targetWidth, targetHeight);
        int offsetX = (targetWidth - fgW) / 2;
        int offsetY = (targetHeight - fgH) / 2;
        Device.For(targetWidth, targetHeight, new AmbientCompositeShader(bgBlurred, fgResized, output, fgW, fgH, offsetX, offsetY));
        return output;
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct CopyRgbaToFloat4Shader(
    ReadOnlyTexture2D<Rgba32, float4> src,
    ReadWriteTexture2D<float4> dst) : IComputeShader
{
    public void Execute()
    {
        dst[ThreadIds.XY] = src[ThreadIds.XY];
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct CopyFloat4ToRgbaShader(
    ReadWriteTexture2D<float4> src,
    ReadWriteTexture2D<Rgba32, float4> dst) : IComputeShader
{
    public void Execute()
    {
        dst[ThreadIds.XY] = Hlsl.Clamp(src[ThreadIds.XY], 0f, 1f);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct CopyFloat4TextureShader(
    ReadWriteTexture2D<float4> src,
    ReadWriteTexture2D<float4> dst) : IComputeShader
{
    public void Execute()
    {
        dst[ThreadIds.XY] = src[ThreadIds.XY];
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct DespeckleFlatRegionsShader(
    ReadWriteTexture2D<float4> inTex,
    ReadWriteTexture2D<float4> outTex,
    float threshold) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        int w = inTex.Width;
        int h = inTex.Height;

        float4 c = inTex[p];
        float3 n = inTex[Hlsl.Clamp(p + new int2(0, -1), int2.Zero, new int2(w - 1, h - 1))].RGB;
        float3 s = inTex[Hlsl.Clamp(p + new int2(0, 1), int2.Zero, new int2(w - 1, h - 1))].RGB;
        float3 e = inTex[Hlsl.Clamp(p + new int2(1, 0), int2.Zero, new int2(w - 1, h - 1))].RGB;
        float3 wPx = inTex[Hlsl.Clamp(p + new int2(-1, 0), int2.Zero, new int2(w - 1, h - 1))].RGB;

        float3 neighborAvg = (n + s + e + wPx) * 0.25f;
        float3 neighborSpread = Hlsl.Max(Hlsl.Max(n, s), Hlsl.Max(e, wPx)) - Hlsl.Min(Hlsl.Min(n, s), Hlsl.Min(e, wPx));
        float maxSpread = Hlsl.Max(neighborSpread.R, Hlsl.Max(neighborSpread.G, neighborSpread.B));
        float diff = Hlsl.Length(c.RGB - neighborAvg);

        if (maxSpread < threshold * 2.5f && diff > threshold * 0.35f)
            outTex[p] = new float4(neighborAvg, c.A);
        else
            outTex[p] = c;
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct BilateralDenoiseShader(
    ReadWriteTexture2D<float4> inTex,
    ReadWriteTexture2D<float4> outTex,
    float strength) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        int w = inTex.Width;
        int h = inTex.Height;

        float4 center = inTex[p];
        if (strength <= 0.0001f)
        {
            outTex[p] = center;
            return;
        }

        float3 sum = float3.Zero;
        float weightSum = 0.0f;
        float invColorSigmaSq = 1.0f / (2.0f * strength * strength + 1e-6f);
        float invSpatialSigmaSq = 1.0f / (2.0f * 2.2f * 2.2f);

        for (int dy = -3; dy <= 3; dy++)
        {
            for (int dx = -3; dx <= 3; dx++)
            {
                int2 sp = Hlsl.Clamp(p + new int2(dx, dy), int2.Zero, new int2(w - 1, h - 1));
                float3 sample = inTex[sp].RGB;
                float3 diff = sample - center.RGB;
                float distSq = dx * dx + dy * dy;
                float colorDistSq = Hlsl.Dot(diff, diff);
                float weight = Hlsl.Exp(-distSq * invSpatialSigmaSq - colorDistSq * invColorSigmaSq);
                sum += sample * weight;
                weightSum += weight;
            }
        }

        outTex[p] = new float4(sum / Hlsl.Max(weightSum, 1e-5f), center.A);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct ContrastAdaptiveSharpenShader(
    ReadWriteTexture2D<float4> inTex,
    ReadWriteTexture2D<float4> outTex,
    float sharpness) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        int w = inTex.Width;
        int h = inTex.Height;
        float4 c = inTex[p];

        if (sharpness <= 0.001f)
        {
            outTex[p] = c;
            return;
        }

        float3 n = inTex[Hlsl.Clamp(p + new int2(0, -1), int2.Zero, new int2(w - 1, h - 1))].RGB;
        float3 s = inTex[Hlsl.Clamp(p + new int2(0, 1), int2.Zero, new int2(w - 1, h - 1))].RGB;
        float3 e = inTex[Hlsl.Clamp(p + new int2(1, 0), int2.Zero, new int2(w - 1, h - 1))].RGB;
        float3 wPx = inTex[Hlsl.Clamp(p + new int2(-1, 0), int2.Zero, new int2(w - 1, h - 1))].RGB;

        float3 minRGB = Hlsl.Min(c.RGB, Hlsl.Min(Hlsl.Min(n, s), Hlsl.Min(e, wPx)));
        float3 maxRGB = Hlsl.Max(c.RGB, Hlsl.Max(Hlsl.Max(n, s), Hlsl.Max(e, wPx)));
        float3 range = Hlsl.Max(maxRGB - minRGB, new float3(1e-4f, 1e-4f, 1e-4f));

        // Match macOS Metal CAS: noise gate + halo guard on high-contrast edges
        float maxRange = Hlsl.Max(range.R, Hlsl.Max(range.G, range.B));
        float noiseGate = Hlsl.SmoothStep(0.03f, 0.10f, maxRange);

        float3 amp = Hlsl.Clamp(Hlsl.Min(minRGB, 1.0f - maxRGB) / Hlsl.Max(maxRGB, new float3(1e-4f, 1e-4f, 1e-4f)), 0.0f, 1.0f);
        amp = Hlsl.Sqrt(amp);

        float peak = -1.0f / Hlsl.Lerp(7.5f, 3.0f, Hlsl.Clamp(sharpness / 1.5f, 0.0f, 1.0f));
        float3 haloGuard = 1.0f - Hlsl.SmoothStep(new float3(0.40f, 0.40f, 0.40f), new float3(0.95f, 0.95f, 0.95f), range);
        float3 wgt = amp * peak * noiseGate * haloGuard;

        float3 result = (c.RGB + (n + s + e + wPx) * wgt) / (1.0f + 4.0f * wgt);
        outTex[p] = new float4(Hlsl.Clamp(result, 0.0f, 1.0f), c.A);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct ToneAndClarityShader(
    ReadWriteTexture2D<float4> inTex,
    ReadWriteTexture2D<float4> outTex,
    int width,
    int height,
    float clarity,
    float vibrance,
    float contrast,
    float warmth,
    float vignette) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float4 c = inTex[p];
        float3 rgb = c.RGB;

        // Clarity (smooth 5x5 Gaussian unsharp mask — matches macOS CIUnsharpMask)
        if (clarity > 0.001f)
        {
            float3 blur = float3.Zero;
            float wSum = 0.0f;
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    float gw = Hlsl.Exp(-(dx * dx + dy * dy) / (2.0f * 1.4f * 1.4f));
                    int2 sp = Hlsl.Clamp(p + new int2(dx, dy), int2.Zero, new int2(width - 1, height - 1));
                    blur += inTex[sp].RGB * gw;
                    wSum += gw;
                }
            }
            blur /= wSum;
            rgb = rgb + (rgb - blur) * (clarity * 0.9f);
        }

        // Contrast around 0.5
        rgb = (rgb - 0.5f) * contrast + 0.5f;

        // Warmth (temperature shift)
        if (Hlsl.Abs(warmth) > 0.001f)
        {
            rgb.R += warmth * 0.06f;
            rgb.B -= warmth * 0.06f;
        }

        // Vibrance (boosts less-saturated colors more than already-saturated ones)
        if (Hlsl.Abs(vibrance) > 0.001f)
        {
            float luma = Hlsl.Dot(rgb, new float3(0.2126f, 0.7152f, 0.0722f));
            float maxC = Hlsl.Max(rgb.R, Hlsl.Max(rgb.G, rgb.B));
            float minC = Hlsl.Min(rgb.R, Hlsl.Min(rgb.G, rgb.B));
            float sat = maxC - minC;
            float amt = vibrance * (1.0f - sat);
            rgb = Hlsl.Lerp(new float3(luma, luma, luma), rgb, 1.0f + amt);
        }

        // Vignette
        if (vignette > 0.001f)
        {
            float2 uv = new float2((float)p.X / width - 0.5f, (float)p.Y / height - 0.5f);
            float dist = Hlsl.Length(uv) * 1.4142f;
            float vig = 1.0f - vignette * 0.65f * Hlsl.SmoothStep(0.35f, 1.15f, dist);
            rgb *= vig;
        }

        outTex[p] = new float4(Hlsl.Clamp(rgb, 0.0f, 1.0f), c.A);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct AntiBandingGrainShader(
    ReadWriteTexture2D<float4> inTex,
    ReadWriteTexture2D<float4> outTex,
    float grainAmount) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float4 c = inTex[p];
        if (grainAmount <= 0.0001f)
        {
            outTex[p] = c;
            return;
        }

        float3 p3 = Hlsl.Frac(new float3(p.X, p.Y, p.X) * 0.1031f);
        p3 += Hlsl.Dot(p3, p3.YZX + 33.33f);
        float noise = Hlsl.Frac((p3.X + p3.Y) * p3.Z) - 0.5f;

        float3 outRgb = Hlsl.Clamp(c.RGB + noise * grainAmount * 0.08f, 0.0f, 1.0f);
        outTex[p] = new float4(outRgb, c.A);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct LanczosHorizontalShader(
    ReadWriteTexture2D<float4> src,
    ReadWriteTexture2D<float4> dst,
    int srcWidth,
    int dstWidth) : IComputeShader
{
    private static float Lanczos3(float x)
    {
        if (Hlsl.Abs(x) < 1e-5f) return 1.0f;
        if (Hlsl.Abs(x) >= 3.0f) return 0.0f;
        float pix = 3.14159265f * x;
        return (Hlsl.Sin(pix) / pix) * (Hlsl.Sin(pix / 3.0f) / (pix / 3.0f));
    }

    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float scale = (float)srcWidth / dstWidth;
        float center = (p.X + 0.5f) * scale - 0.5f;
        int start = (int)Hlsl.Floor(center) - 2;
        int end = (int)Hlsl.Floor(center) + 3;

        float4 sum = float4.Zero;
        float weightSum = 0.0f;
        for (int sx = start; sx <= end; sx++)
        {
            int cx = Hlsl.Clamp(sx, 0, srcWidth - 1);
            float w = Lanczos3(center - sx);
            sum += src[cx, p.Y] * w;
            weightSum += w;
        }

        dst[p] = Hlsl.Clamp(sum / Hlsl.Max(weightSum, 1e-5f), 0.0f, 1.0f);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct LanczosVerticalShader(
    ReadWriteTexture2D<float4> src,
    ReadWriteTexture2D<float4> dst,
    int srcHeight,
    int dstHeight) : IComputeShader
{
    private static float Lanczos3(float x)
    {
        if (Hlsl.Abs(x) < 1e-5f) return 1.0f;
        if (Hlsl.Abs(x) >= 3.0f) return 0.0f;
        float pix = 3.14159265f * x;
        return (Hlsl.Sin(pix) / pix) * (Hlsl.Sin(pix / 3.0f) / (pix / 3.0f));
    }

    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float scale = (float)srcHeight / dstHeight;
        float center = (p.Y + 0.5f) * scale - 0.5f;
        int start = (int)Hlsl.Floor(center) - 2;
        int end = (int)Hlsl.Floor(center) + 3;

        float4 sum = float4.Zero;
        float weightSum = 0.0f;
        for (int sy = start; sy <= end; sy++)
        {
            int cy = Hlsl.Clamp(sy, 0, srcHeight - 1);
            float w = Lanczos3(center - sy);
            sum += src[p.X, cy] * w;
            weightSum += w;
        }

        dst[p] = Hlsl.Clamp(sum / Hlsl.Max(weightSum, 1e-5f), 0.0f, 1.0f);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct DslrBokehDiskShader(
    ReadWriteTexture2D<float4> srcTex,
    ReadWriteTexture2D<float> subjectMask,
    ReadWriteTexture2D<float4> outTex,
    int width,
    int height,
    int maskWidth,
    int maskHeight,
    int excludeForeground,
    float radius,
    float ringAmount) : IComputeShader
{
    private float SampleMaskBilinear(float2 uv)
    {
        float fx = Hlsl.Clamp(uv.X * (maskWidth - 1), 0.0f, maskWidth - 1);
        float fy = Hlsl.Clamp(uv.Y * (maskHeight - 1), 0.0f, maskHeight - 1);
        int x0 = (int)Hlsl.Floor(fx);
        int y0 = (int)Hlsl.Floor(fy);
        int x1 = Hlsl.Min(x0 + 1, maskWidth - 1);
        int y1 = Hlsl.Min(y0 + 1, maskHeight - 1);
        float tx = fx - x0;
        float ty = fy - y0;

        float m00 = subjectMask[x0, y0];
        float m10 = subjectMask[x1, y0];
        float m01 = subjectMask[x0, y1];
        float m11 = subjectMask[x1, y1];
        return Hlsl.Lerp(Hlsl.Lerp(m00, m10, tx), Hlsl.Lerp(m01, m11, tx), ty);
    }

    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float3 acc = float3.Zero;
        float weightSum = 0.0f;
        const int samples = 96;
        const float goldenAngle = 2.39996323f;

        for (int i = 0; i < samples; i++)
        {
            float rNorm = Hlsl.Sqrt((i + 0.5f) / samples);
            float theta = i * goldenAngle;
            float2 offset = new float2(Hlsl.Cos(theta), Hlsl.Sin(theta)) * (rNorm * radius);
            int2 sp = Hlsl.Clamp(p + new int2((int)Hlsl.Round(offset.X), (int)Hlsl.Round(offset.Y)), int2.Zero, new int2(width - 1, height - 1));

            // Exclude foreground subject pixels when blurring background to eliminate subject halos!
            float bgWeight = 1.0f;
            if (excludeForeground == 1)
            {
                float2 suv = new float2((float)sp.X / width, (float)sp.Y / height);
                float fg = SampleMaskBilinear(suv);
                bgWeight = Hlsl.Max(0.02f, 1.0f - Hlsl.SmoothStep(0.15f, 0.65f, fg));
            }

            float3 sRgb = srcTex[sp].RGB;
            float luma = Hlsl.Dot(sRgb, new float3(0.2126f, 0.7152f, 0.0722f));
            float ringW = 1.0f + ringAmount * 1.4f * Hlsl.SmoothStep(0.65f, 1.0f, rNorm);
            float highlightW = 1.0f + Hlsl.Pow(Hlsl.Max(luma - 0.62f, 0.0f), 2.0f) * (2.5f + ringAmount * 3.5f);
            float w = bgWeight * ringW * highlightW;

            acc += sRgb * w;
            weightSum += w;
        }

        outTex[p] = new float4(acc / Hlsl.Max(weightSum, 1e-5f), srcTex[p].A);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct BokehCompositeShader(
    ReadWriteTexture2D<float4> sharpTex,
    ReadWriteTexture2D<float4> bokehTex,
    ReadWriteTexture2D<float> subjectMask,
    ReadWriteTexture2D<float4> outTex,
    int width,
    int height,
    int maskWidth,
    int maskHeight,
    int hasMask,
    int mode,
    float softness,
    float focusX,
    float focusY,
    float focusRadius) : IComputeShader
{
    private float SampleMaskBilinear(float2 uv)
    {
        float fx = Hlsl.Clamp(uv.X * (maskWidth - 1), 0.0f, maskWidth - 1);
        float fy = Hlsl.Clamp(uv.Y * (maskHeight - 1), 0.0f, maskHeight - 1);
        int x0 = (int)Hlsl.Floor(fx);
        int y0 = (int)Hlsl.Floor(fy);
        int x1 = Hlsl.Min(x0 + 1, maskWidth - 1);
        int y1 = Hlsl.Min(y0 + 1, maskHeight - 1);
        float tx = fx - x0;
        float ty = fy - y0;

        float m00 = subjectMask[x0, y0];
        float m10 = subjectMask[x1, y0];
        float m01 = subjectMask[x0, y1];
        float m11 = subjectMask[x1, y1];
        return Hlsl.Lerp(Hlsl.Lerp(m00, m10, tx), Hlsl.Lerp(m01, m11, tx), ty);
    }

    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float2 uv = new float2((float)p.X / width, (float)p.Y / height);
        float4 sharp = sharpTex[p];
        float4 bokeh = bokehTex[p];

        float blurFactor = 0.0f;
        if (mode == 1 && hasMask == 1) // AI Subject Bokeh
        {
            float fg = SampleMaskBilinear(uv);
            blurFactor = 1.0f - Hlsl.SmoothStep(0.25f, 0.80f, fg);
        }
        else if (mode == 2) // Radial Focus
        {
            float aspect = (float)width / Hlsl.Max(height, 1);
            float2 delta = new float2((uv.X - focusX) * aspect, uv.Y - focusY);
            float dist = Hlsl.Length(delta);
            float inner = focusRadius * 0.65f;
            float outer = focusRadius * 1.45f + 0.05f * softness;
            blurFactor = Hlsl.SmoothStep(inner, outer, dist);
        }
        else if (mode == 3) // Tilt-Shift
        {
            float dist = Hlsl.Abs(uv.Y - focusY);
            float inner = focusRadius * 0.5f;
            float outer = focusRadius * 1.3f + 0.05f * softness;
            blurFactor = Hlsl.SmoothStep(inner, outer, dist);
        }

        outTex[p] = new float4(Hlsl.Lerp(sharp.RGB, bokeh.RGB, blurFactor), sharp.A);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct CompositeCenteredShader(
    ReadWriteTexture2D<float4> fg,
    ReadWriteTexture2D<float4> dst,
    int fgW,
    int fgH,
    int offsetX,
    int offsetY) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        int fx = p.X - offsetX;
        int fy = p.Y - offsetY;
        if (fx >= 0 && fx < fgW && fy >= 0 && fy < fgH)
            dst[p] = fg[fx, fy];
        else
            dst[p] = new float4(0f, 0f, 0f, 1f);
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct AmbientCompositeShader(
    ReadWriteTexture2D<float4> bg,
    ReadWriteTexture2D<float4> fg,
    ReadWriteTexture2D<float4> dst,
    int fgW,
    int fgH,
    int offsetX,
    int offsetY) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        int fx = p.X - offsetX;
        int fy = p.Y - offsetY;
        if (fx >= 0 && fx < fgW && fy >= 0 && fy < fgH)
            dst[p] = fg[fx, fy];
        else
            dst[p] = bg[p] * new float4(0.85f, 0.85f, 0.85f, 1.0f);
    }
}
