using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ComputeSharp;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Wallpaper4x.Core.Engine;

/// <summary>
/// DirectML GPU-accelerated ONNX super-resolution engine with overlapping tile inference
/// and 2D feathered blending. Works on NVIDIA, AMD, and Intel GPUs via DirectX 12 DirectML.
/// </summary>
public sealed class OnnxDirectMLUpscaler : IDisposable
{
    private readonly string _modelPath;
    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly string _outputName;
    private readonly int _tileSize;
    private readonly bool _isFloat16;
    private readonly int _scaleFactor;

    public OnnxDirectMLUpscaler(string modelPath, int deviceId = 0)
    {
        _modelPath = modelPath;
        var opts = new SessionOptions
        {
            EnableMemoryPattern = false,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
        };

        try
        {
            opts.AppendExecutionProvider_DML(deviceId);
        }
        catch
        {
            // Fallback to CPU if DirectML is unavailable in a headless test runner
        }

        _session = new InferenceSession(modelPath, opts);
        var inMeta = _session.InputMetadata.First();
        _inputName = inMeta.Key;
        _outputName = _session.OutputMetadata.First().Key;
        _isFloat16 = inMeta.Value.ElementDataType == TensorElementType.Float16;

        // Inspect spatial dimensions: if fixed (e.g. 128), use that exact tile size; otherwise 256
        var dims = inMeta.Value.Dimensions;
        if (dims.Length == 4 && dims[2] > 0 && dims[3] > 0)
            _tileSize = Math.Min(dims[2], dims[3]);
        else
            _tileSize = 256;

        // Detect scale factor from output dims if fixed, otherwise default 4x
        var outDims = _session.OutputMetadata[_outputName].Dimensions;
        if (dims.Length == 4 && outDims.Length == 4 && dims[2] > 0 && outDims[2] > 0)
            _scaleFactor = Math.Max(1, outDims[2] / dims[2]);
        else
            _scaleFactor = 4;
    }

    public int ScaleFactor => _scaleFactor;

    public (float4[] Pixels, int Width, int Height) Upscale(
        float4[] sourcePixels,
        int srcW,
        int srcH,
        Action<double, string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        int outW = srcW * _scaleFactor;
        int outH = srcH * _scaleFactor;

        var accumR = new float[outW * outH];
        var accumG = new float[outW * outH];
        var accumB = new float[outW * outH];
        var accumW = new float[outW * outH];

        int overlap = Math.Min(16, _tileSize / 8);
        int step = Math.Max(16, _tileSize - overlap * 2);

        var tiles = new List<(int X, int Y)>();
        for (int y = 0; y < srcH; y += step)
        {
            for (int x = 0; x < srcW; x += step)
            {
                int tx = Math.Min(x, Math.Max(0, srcW - _tileSize));
                int ty = Math.Min(y, Math.Max(0, srcH - _tileSize));
                if (!tiles.Contains((tx, ty)))
                    tiles.Add((tx, ty));
                if (tx + _tileSize >= srcW) break;
            }
            if (y + _tileSize >= srcH) break;
        }

        // Precompute 2D feathered weight per tile with neighbor-aware border preservation
        int outTile = _tileSize * _scaleFactor;
        int outOverlap = overlap * _scaleFactor;

        for (int idx = 0; idx < tiles.Count; idx++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (tx, ty) = tiles[idx];
            progress?.Invoke(0.1 + 0.78 * ((double)idx / tiles.Count), $"DirectML GPU upscaling tile {idx + 1}/{tiles.Count}...");

            var (tileR, tileG, tileB) = RunTile(sourcePixels, srcW, srcH, tx, ty);

            int dstStartX = tx * _scaleFactor;
            int dstStartY = ty * _scaleFactor;
            bool hasLeft = tx > 0;
            bool hasTop = ty > 0;
            bool hasRight = tx + _tileSize < srcW;
            bool hasBottom = ty + _tileSize < srcH;

            for (int dy = 0; dy < outTile; dy++)
            {
                int gy = dstStartY + dy;
                if (gy < 0 || gy >= outH) continue;
                int rowOffset = gy * outW;
                int tileRow = dy * outTile;

                float wy = 1.0f;
                if (outOverlap > 0)
                {
                    if (hasTop && dy < outOverlap) wy = Math.Min(wy, (dy + 1.0f) / (outOverlap + 1.0f));
                    if (hasBottom && dy >= outTile - outOverlap) wy = Math.Min(wy, (outTile - dy) / (outOverlap + 1.0f));
                }

                for (int dx = 0; dx < outTile; dx++)
                {
                    int gx = dstStartX + dx;
                    if (gx < 0 || gx >= outW) continue;

                    float wx = 1.0f;
                    if (outOverlap > 0)
                    {
                        if (hasLeft && dx < outOverlap) wx = Math.Min(wx, (dx + 1.0f) / (outOverlap + 1.0f));
                        if (hasRight && dx >= outTile - outOverlap) wx = Math.Min(wx, (outTile - dx) / (outOverlap + 1.0f));
                    }

                    float w = Math.Max(0.01f, wx * wy);
                    int outIdx = rowOffset + gx;
                    int tIdx = tileRow + dx;
                    accumR[outIdx] += tileR[tIdx] * w;
                    accumG[outIdx] += tileG[tIdx] * w;
                    accumB[outIdx] += tileB[tIdx] * w;
                    accumW[outIdx] += w;
                }
            }
        }

        var output = new float4[outW * outH];
        for (int i = 0; i < output.Length; i++)
        {
            float w = Math.Max(accumW[i], 1e-5f);
            float r = Math.Clamp(accumR[i] / w, 0f, 1f);
            float g = Math.Clamp(accumG[i] / w, 0f, 1f);
            float b = Math.Clamp(accumB[i] / w, 0f, 1f);
            output[i] = new float4(r, g, b, 1.0f);
        }

        return (output, outW, outH);
    }

    private (float[] R, float[] G, float[] B) RunTile(float4[] src, int srcW, int srcH, int tx, int ty)
    {
        int planeSize = _tileSize * _tileSize;
        NamedOnnxValue inputVal;

        if (_isFloat16)
        {
            var tensor = new DenseTensor<Float16>(new[] { 1, 3, _tileSize, _tileSize });
            var span = tensor.Buffer.Span;
            for (int y = 0; y < _tileSize; y++)
            {
                int sy = Math.Clamp(ty + y, 0, srcH - 1);
                for (int x = 0; x < _tileSize; x++)
                {
                    int sx = Math.Clamp(tx + x, 0, srcW - 1);
                    var px = src[sy * srcW + sx];
                    int offset = y * _tileSize + x;
                    span[offset] = (Float16)px.R;
                    span[planeSize + offset] = (Float16)px.G;
                    span[2 * planeSize + offset] = (Float16)px.B;
                }
            }
            inputVal = NamedOnnxValue.CreateFromTensor(_inputName, tensor);
        }
        else
        {
            var tensor = new DenseTensor<float>(new[] { 1, 3, _tileSize, _tileSize });
            var span = tensor.Buffer.Span;
            for (int y = 0; y < _tileSize; y++)
            {
                int sy = Math.Clamp(ty + y, 0, srcH - 1);
                for (int x = 0; x < _tileSize; x++)
                {
                    int sx = Math.Clamp(tx + x, 0, srcW - 1);
                    var px = src[sy * srcW + sx];
                    int offset = y * _tileSize + x;
                    span[offset] = px.R;
                    span[planeSize + offset] = px.G;
                    span[2 * planeSize + offset] = px.B;
                }
            }
            inputVal = NamedOnnxValue.CreateFromTensor(_inputName, tensor);
        }

        using var results = _session.Run([inputVal]);
        var outTile = _tileSize * _scaleFactor;
        int outPlane = outTile * outTile;
        var outR = new float[outPlane];
        var outG = new float[outPlane];
        var outB = new float[outPlane];

        var first = results.First();
        if (first.ElementType == TensorElementType.Float16)
        {
            var t = first.AsTensor<Float16>();
            for (int i = 0; i < outPlane; i++)
            {
                outR[i] = Math.Clamp((float)t.GetValue(i), 0f, 1f);
                outG[i] = Math.Clamp((float)t.GetValue(outPlane + i), 0f, 1f);
                outB[i] = Math.Clamp((float)t.GetValue(2 * outPlane + i), 0f, 1f);
            }
        }
        else
        {
            var t = first.AsTensor<float>();
            for (int i = 0; i < outPlane; i++)
            {
                outR[i] = Math.Clamp(t.GetValue(i), 0f, 1f);
                outG[i] = Math.Clamp(t.GetValue(outPlane + i), 0f, 1f);
                outB[i] = Math.Clamp(t.GetValue(2 * outPlane + i), 0f, 1f);
            }
        }

        return (outR, outG, outB);
    }

    private static float[] BuildFeatherMask(int size, int overlap)
    {
        var mask = new float[size * size];
        for (int y = 0; y < size; y++)
        {
            float wy = 1.0f;
            if (overlap > 0)
            {
                if (y < overlap) wy = Math.Min(wy, (y + 1.0f) / (overlap + 1.0f));
                if (y >= size - overlap) wy = Math.Min(wy, (size - y) / (overlap + 1.0f));
            }
            for (int x = 0; x < size; x++)
            {
                float wx = 1.0f;
                if (overlap > 0)
                {
                    if (x < overlap) wx = Math.Min(wx, (x + 1.0f) / (overlap + 1.0f));
                    if (x >= size - overlap) wx = Math.Min(wx, (size - x) / (overlap + 1.0f));
                }
                mask[y * size + x] = Math.Max(0.01f, wx * wy);
            }
        }
        return mask;
    }

    public void Dispose() => _session.Dispose();
}
