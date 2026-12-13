using System;
using System.Collections.Generic;
using ComputeSharp;

namespace Wallpaper4x.Core.Engine;

/// <summary>
/// Hardware-accelerated DirectX 12 GPU Smart Eraser (Multi-Scale Pyramid + Harmonic Diffusion + PatchMatch Inpainting).
/// Runs 100% locally on the Windows GPU via ComputeSharp with zero external model downloads.
/// </summary>
public sealed class DirectXInpainter
{
    public static DirectXInpainter Shared { get; } = new();

    private readonly GraphicsDevice _device;

    private DirectXInpainter()
    {
        _device = GraphicsDevice.GetDefault();
    }

    public ReadWriteTexture2D<float4> Inpaint(
        ReadWriteTexture2D<float4> source,
        ReadOnlySpan<float> maskValues, // 0 = keep, 1 = erase
        int width,
        int height)
    {
        using var maskTex = _device.AllocateReadWriteTexture2D<float>(width, height);
        maskTex.CopyFrom(maskValues);

        // Dilate mask by 2px to cleanly cover brush feather edges
        using var dilatedMask = _device.AllocateReadWriteTexture2D<float>(width, height);
        _device.For(width, height, new DilateMaskShader(maskTex, dilatedMask));

        // Build multi-scale pyramid
        var imgPyramid = new List<ReadWriteTexture2D<float4>>();
        var maskPyramid = new List<ReadWriteTexture2D<float>>();

        var curImg = _device.AllocateReadWriteTexture2D<float4>(width, height);
        _device.For(width, height, new CopyFloat4TextureShader(source, curImg));
        var curMask = _device.AllocateReadWriteTexture2D<float>(width, height);
        _device.For(width, height, new CopyFloatMaskShader(dilatedMask, curMask));

        imgPyramid.Add(curImg);
        maskPyramid.Add(curMask);

        while (curImg.Width > 32 && curImg.Height > 32)
        {
            int nw = Math.Max(16, curImg.Width / 2);
            int nh = Math.Max(16, curImg.Height / 2);
            var nextImg = _device.AllocateReadWriteTexture2D<float4>(nw, nh);
            var nextMask = _device.AllocateReadWriteTexture2D<float>(nw, nh);
            _device.For(nw, nh, new Downsample2xShader(curImg, curMask, nextImg, nextMask));
            imgPyramid.Add(nextImg);
            maskPyramid.Add(nextMask);
            curImg = nextImg;
            curMask = nextMask;
        }

        try
        {
            // Coarse-to-fine harmonic diffusion + PatchMatch refinement
            for (int level = imgPyramid.Count - 1; level >= 0; level--)
            {
                var lvlImg = imgPyramid[level];
                var lvlMask = maskPyramid[level];
                int lw = lvlImg.Width;
                int lh = lvlImg.Height;

                if (level == imgPyramid.Count - 1)
                {
                    using var tmpImg = _device.AllocateReadWriteTexture2D<float4>(lw, lh);
                    for (int iter = 0; iter < 48; iter++)
                    {
                        _device.For(lw, lh, new HarmonicDiffuseStepShader(lvlImg, lvlMask, tmpImg));
                        _device.For(lw, lh, new CopyFloat4TextureShader(tmpImg, lvlImg));
                    }
                }
                else
                {
                    // Upsample hole initialization from coarser level
                    var coarseImg = imgPyramid[level + 1];
                    _device.For(lw, lh, new UpsampleHoleShader(coarseImg, lvlMask, lvlImg));
                }

                // PatchMatch NNF on GPU
                using var nnfA = _device.AllocateReadWriteTexture2D<int2>(lw, lh);
                using var nnfB = _device.AllocateReadWriteTexture2D<int2>(lw, lh);
                _device.For(lw, lh, new InitNnfShader(lvlMask, nnfA, lw, lh));

                int maxDim = Math.Max(lw, lh);
                int iterations = level == 0 ? 4 : 6;
                for (int iter = 0; iter < iterations; iter++)
                {
                    int jump = Math.Max(1, maxDim / (1 << (iter + 1)));
                    _device.For(lw, lh, new PatchMatchStepShader(lvlImg, lvlMask, nnfA, nnfB, (uint)iter, jump, lw, lh));
                    _device.For(lw, lh, new CopyInt2Shader(nnfB, nnfA));
                }

                using var voted = _device.AllocateReadWriteTexture2D<float4>(lw, lh);
                _device.For(lw, lh, new PatchVoteShader(lvlImg, lvlMask, nnfA, voted, lw, lh));
                _device.For(lw, lh, new CopyFloat4TextureShader(voted, lvlImg));
            }

            // Feathered composite with original source outside mask
            var finalOut = _device.AllocateReadWriteTexture2D<float4>(width, height);
            _device.For(width, height, new FeatherCompositeShader(source, imgPyramid[0], dilatedMask, finalOut));
            return finalOut;
        }
        finally
        {
            foreach (var tex in imgPyramid) tex.Dispose();
            foreach (var m in maskPyramid) m.Dispose();
        }
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct CopyFloatMaskShader(
    ReadWriteTexture2D<float> src,
    ReadWriteTexture2D<float> dst) : IComputeShader
{
    public void Execute() => dst[ThreadIds.XY] = src[ThreadIds.XY];
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct CopyInt2Shader(
    ReadWriteTexture2D<int2> src,
    ReadWriteTexture2D<int2> dst) : IComputeShader
{
    public void Execute() => dst[ThreadIds.XY] = src[ThreadIds.XY];
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct DilateMaskShader(
    ReadWriteTexture2D<float> inMask,
    ReadWriteTexture2D<float> outMask) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        int w = inMask.Width;
        int h = inMask.Height;
        float maxVal = 0.0f;
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                int2 sp = Hlsl.Clamp(p + new int2(dx, dy), int2.Zero, new int2(w - 1, h - 1));
                maxVal = Hlsl.Max(maxVal, inMask[sp]);
            }
        }
        outMask[p] = maxVal;
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct Downsample2xShader(
    ReadWriteTexture2D<float4> inImg,
    ReadWriteTexture2D<float> inMask,
    ReadWriteTexture2D<float4> outImg,
    ReadWriteTexture2D<float> outMask) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        int inW = inImg.Width;
        int inH = inImg.Height;
        int2 baseP = p * 2;

        float4 knownSum = float4.Zero;
        float knownCount = 0.0f;
        float4 allSum = float4.Zero;

        for (int dy = 0; dy < 2; dy++)
        {
            for (int dx = 0; dx < 2; dx++)
            {
                int2 sp = Hlsl.Clamp(baseP + new int2(dx, dy), int2.Zero, new int2(inW - 1, inH - 1));
                float4 c = inImg[sp];
                float m = inMask[sp];
                allSum += c;
                if (m < 0.5f)
                {
                    knownSum += c;
                    knownCount += 1.0f;
                }
            }
        }

        if (knownCount > 0.0f)
        {
            outImg[p] = knownSum / knownCount;
            outMask[p] = 0.0f;
        }
        else
        {
            outImg[p] = allSum * 0.25f;
            outMask[p] = 1.0f;
        }
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct HarmonicDiffuseStepShader(
    ReadWriteTexture2D<float4> inImg,
    ReadWriteTexture2D<float> mask,
    ReadWriteTexture2D<float4> outImg) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        if (mask[p] < 0.5f)
        {
            outImg[p] = inImg[p];
            return;
        }

        int w = inImg.Width;
        int h = inImg.Height;
        float4 n = inImg[Hlsl.Clamp(p + new int2(0, -1), int2.Zero, new int2(w - 1, h - 1))];
        float4 s = inImg[Hlsl.Clamp(p + new int2(0, 1), int2.Zero, new int2(w - 1, h - 1))];
        float4 e = inImg[Hlsl.Clamp(p + new int2(1, 0), int2.Zero, new int2(w - 1, h - 1))];
        float4 wPx = inImg[Hlsl.Clamp(p + new int2(-1, 0), int2.Zero, new int2(w - 1, h - 1))];
        outImg[p] = (n + s + e + wPx) * 0.25f;
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct UpsampleHoleShader(
    ReadWriteTexture2D<float4> coarseImg,
    ReadWriteTexture2D<float> fineMask,
    ReadWriteTexture2D<float4> fineImg) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        if (fineMask[p] < 0.5f) return;
        int cx = Hlsl.Clamp(p.X / 2, 0, coarseImg.Width - 1);
        int cy = Hlsl.Clamp(p.Y / 2, 0, coarseImg.Height - 1);
        fineImg[p] = coarseImg[cx, cy];
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct InitNnfShader(
    ReadWriteTexture2D<float> mask,
    ReadWriteTexture2D<int2> nnf,
    int width,
    int height) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        if (mask[p] < 0.5f)
        {
            nnf[p] = p;
            return;
        }

        float3 p3 = Hlsl.Frac(new float3(p.X, p.Y, p.X + 7) * 0.1031f);
        p3 += Hlsl.Dot(p3, p3.YZX + 33.33f);
        float rx = Hlsl.Frac((p3.X + p3.Y) * p3.Z);
        float ry = Hlsl.Frac((p3.Y + p3.Z) * p3.X);
        nnf[p] = new int2((int)(rx * (width - 1)), (int)(ry * (height - 1)));
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct PatchMatchStepShader(
    ReadWriteTexture2D<float4> img,
    ReadWriteTexture2D<float> mask,
    ReadWriteTexture2D<int2> nnfIn,
    ReadWriteTexture2D<int2> nnfOut,
    uint iteration,
    int jumpStep,
    int width,
    int height) : IComputeShader
{
    private float PatchCost(int2 a, int2 b)
    {
        if (mask[b] >= 0.5f) return 1e6f;
        float cost = 0.0f;
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                int2 pa = Hlsl.Clamp(a + new int2(dx, dy), int2.Zero, new int2(width - 1, height - 1));
                int2 pb = Hlsl.Clamp(b + new int2(dx, dy), int2.Zero, new int2(width - 1, height - 1));
                if (mask[pb] >= 0.5f)
                    cost += 2.0f;
                else
                {
                    float3 diff = img[pa].RGB - img[pb].RGB;
                    cost += Hlsl.Dot(diff, diff);
                }
            }
        }
        return cost;
    }

    public void Execute()
    {
        int2 p = ThreadIds.XY;
        if (mask[p] < 0.5f)
        {
            nnfOut[p] = p;
            return;
        }

        int2 best = nnfIn[p];
        float bestCost = PatchCost(p, best);

        // Neighbor propagation
        for (int i = 0; i < 4; i++)
        {
            int2 off = i == 0 ? new int2(-1, 0) : i == 1 ? new int2(1, 0) : i == 2 ? new int2(0, -1) : new int2(0, 1);
            int2 nb = Hlsl.Clamp(p + off, int2.Zero, new int2(width - 1, height - 1));
            int2 cand = Hlsl.Clamp(nnfIn[nb] - off, int2.Zero, new int2(width - 1, height - 1));
            float c = PatchCost(p, cand);
            if (c < bestCost)
            {
                bestCost = c;
                best = cand;
            }
        }

        // Random jump search
        float3 p3 = Hlsl.Frac(new float3(p.X + iteration * 13, p.Y + iteration * 29, iteration) * 0.1031f);
        p3 += Hlsl.Dot(p3, p3.YZX + 33.33f);
        float rx = Hlsl.Frac((p3.X + p3.Y) * p3.Z) * 2.0f - 1.0f;
        float ry = Hlsl.Frac((p3.Y + p3.Z) * p3.X) * 2.0f - 1.0f;
        int2 randCand = Hlsl.Clamp(best + new int2((int)(rx * jumpStep), (int)(ry * jumpStep)), int2.Zero, new int2(width - 1, height - 1));
        float rc = PatchCost(p, randCand);
        if (rc < bestCost)
        {
            best = randCand;
        }

        nnfOut[p] = best;
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct PatchVoteShader(
    ReadWriteTexture2D<float4> img,
    ReadWriteTexture2D<float> mask,
    ReadWriteTexture2D<int2> nnf,
    ReadWriteTexture2D<float4> outImg,
    int width,
    int height) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        if (mask[p] < 0.5f)
        {
            outImg[p] = img[p];
            return;
        }

        float3 sum = float3.Zero;
        float weightSum = 0.0f;
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                int2 q = Hlsl.Clamp(p + new int2(dx, dy), int2.Zero, new int2(width - 1, height - 1));
                int2 src = Hlsl.Clamp(nnf[q] - new int2(dx, dy), int2.Zero, new int2(width - 1, height - 1));
                if (mask[src] < 0.5f)
                {
                    sum += img[src].RGB;
                    weightSum += 1.0f;
                }
            }
        }

        if (weightSum > 0.0f)
            outImg[p] = new float4(sum / weightSum, img[p].A);
        else
            outImg[p] = img[p];
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct FeatherCompositeShader(
    ReadWriteTexture2D<float4> original,
    ReadWriteTexture2D<float4> inpainted,
    ReadWriteTexture2D<float> mask,
    ReadWriteTexture2D<float4> dst) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float m = mask[p];
        dst[p] = Hlsl.Lerp(original[p], inpainted[p], Hlsl.Clamp(m, 0.0f, 1.0f));
    }
}
