using System;
using System.Linq;
using ComputeSharp;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Wallpaper4x.Core.Models;

namespace Wallpaper4x.Core.Engine;

/// <summary>
/// DirectML GPU AI Subject Segmentation (RMBG-1.4 ONNX) with GPU center-saliency fallback.
/// Produces a 0..1 foreground mask used for AI Subject Bokeh and Smart Eraser auto-select.
/// </summary>
public sealed class OnnxSubjectSegmenter
{
    public static OnnxSubjectSegmenter Shared { get; } = new();

    private InferenceSession? _cachedSession;
    private string? _cachedModelPath;

    private OnnxSubjectSegmenter() { }

    public ReadWriteTexture2D<float> GenerateSubjectMask(ReadWriteTexture2D<float4> imageTex)
    {
        var modelPath = OnnxModelManager.Shared.GetSegmentationModelPath();
        if (modelPath is not null)
        {
            try
            {
                return RunRmbgDirectML(imageTex, modelPath);
            }
            catch
            {
                // Fall back to GPU saliency if model fails
            }
        }

        return GenerateHeuristicCenterMask(imageTex);
    }

    private ReadWriteTexture2D<float> RunRmbgDirectML(ReadWriteTexture2D<float4> imageTex, string modelPath)
    {
        if (_cachedSession is null || !string.Equals(_cachedModelPath, modelPath, StringComparison.OrdinalIgnoreCase))
        {
            _cachedSession?.Dispose();
            var opts = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
            try { opts.AppendExecutionProvider_DML(0); } catch { }
            _cachedSession = new InferenceSession(modelPath, opts);
            _cachedModelPath = modelPath;
        }

        const int segSize = 1024;
        using var resized = DirectXImageEngine.Shared.ResizeLanczos(imageTex, segSize, segSize);
        var pixels = DirectXImageEngine.Shared.DownloadFloat4(resized);

        var inMeta = _cachedSession.InputMetadata.First();
        bool isFp16 = inMeta.Value.ElementDataType == TensorElementType.Float16;
        int plane = segSize * segSize;
        NamedOnnxValue inputVal;

        if (isFp16)
        {
            var tensor = new DenseTensor<Float16>(new[] { 1, 3, segSize, segSize });
            var span = tensor.Buffer.Span;
            for (int i = 0; i < plane; i++)
            {
                span[i] = (Float16)(pixels[i].R - 0.5f);
                span[plane + i] = (Float16)(pixels[i].G - 0.5f);
                span[2 * plane + i] = (Float16)(pixels[i].B - 0.5f);
            }
            inputVal = NamedOnnxValue.CreateFromTensor(inMeta.Key, tensor);
        }
        else
        {
            var tensor = new DenseTensor<float>(new[] { 1, 3, segSize, segSize });
            var span = tensor.Buffer.Span;
            for (int i = 0; i < plane; i++)
            {
                span[i] = pixels[i].R - 0.5f;
                span[plane + i] = pixels[i].G - 0.5f;
                span[2 * plane + i] = pixels[i].B - 0.5f;
            }
            inputVal = NamedOnnxValue.CreateFromTensor(inMeta.Key, tensor);
        }

        using var results = _cachedSession.Run([inputVal]);
        var first = results.First();
        var maskData = new float[plane];
        float minV = float.MaxValue, maxV = float.MinValue;

        if (first.ElementType == TensorElementType.Float16)
        {
            var t = first.AsTensor<Float16>();
            for (int i = 0; i < plane; i++)
            {
                float v = (float)t.GetValue(i);
                maskData[i] = v;
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }
        }
        else
        {
            var t = first.AsTensor<float>();
            for (int i = 0; i < plane; i++)
            {
                float v = t.GetValue(i);
                maskData[i] = v;
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }
        }

        float invRange = 1.0f / Math.Max(maxV - minV, 1e-5f);
        for (int i = 0; i < plane; i++)
            maskData[i] = Math.Clamp((maskData[i] - minV) * invRange, 0f, 1f);

        var gpuMask = DirectXImageEngine.Shared.Device.AllocateReadWriteTexture2D<float>(segSize, segSize);
        gpuMask.CopyFrom(maskData);
        return gpuMask;
    }

    private static ReadWriteTexture2D<float> GenerateHeuristicCenterMask(ReadWriteTexture2D<float4> imageTex)
    {
        int w = Math.Min(512, imageTex.Width);
        int h = Math.Min(512, imageTex.Height);
        var mask = DirectXImageEngine.Shared.Device.AllocateReadWriteTexture2D<float>(w, h);
        DirectXImageEngine.Shared.Device.For(w, h, new CenterSaliencyMaskShader(mask, w, h));
        return mask;
    }
}

[ThreadGroupSize(DefaultThreadGroupSizes.XY)]
[GeneratedComputeShaderDescriptor]
public readonly partial struct CenterSaliencyMaskShader(
    ReadWriteTexture2D<float> outMask,
    int width,
    int height) : IComputeShader
{
    public void Execute()
    {
        int2 p = ThreadIds.XY;
        float2 uv = new float2((float)p.X / width - 0.5f, (float)p.Y / height - 0.5f);
        float dist = Hlsl.Length(new float2(uv.X * 1.1f, uv.Y * 0.9f));
        outMask[p] = 1.0f - Hlsl.SmoothStep(0.20f, 0.52f, dist);
    }
}
