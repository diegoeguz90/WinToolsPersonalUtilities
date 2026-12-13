# Agents.md — Wallpaper4x (Windows) Development & AI Agent Guide

## Overview
**Wallpaper4x** is a native Windows WPF application (.NET 8, `net8.0-windows`) designed to upscale images up to **4x** resolution (Real-ESRGAN ONNX), apply optical **Bokeh** and HLSL enhancement filters, erase objects via GPU PatchMatch, and adapt images into desktop wallpapers.

It is architected to maximize **DirectX 12 HLSL Compute Shaders** (`ComputeSharp`) and **DirectML GPU AI Inference** (`Microsoft.ML.OnnxRuntime.DirectML`), supporting NVIDIA, AMD, and Intel GPUs.

## Build, Test & Run Commands

```powershell
# Build & Run Unit Tests
dotnet test Wallpaper4x.sln

# Run GUI
dotnet run --project src/Wallpaper4x.App/Wallpaper4x.App.csproj -c Release

# Publish self-contained .exe
./Scripts/build_app.ps1
```

## Headless CLI Mode
```powershell
.\publish\Wallpaper4x.exe --cli --input photo.jpg --output out.png --scale 4 --engine auto --fit fill --set-wallpaper
```

## Architecture Rules for AI Agents
1. **GPU-First Pipeline**: Keep image pixels in `ReadWriteTexture2D<float4>` GPU VRAM across `DirectXImageEngine` filter passes (`Despeckle`, `BilateralDenoise`, `ContrastAdaptiveSharpen`, `ToneAndClarity`, `OpticalBokeh`, `Lanczos`).
2. **Channel Order**: WPF `PixelFormats.Bgra32` uses BGRA byte order, while `ComputeSharp.Rgba32` uses RGBA. Always convert explicitly at `FilterPipeline` boundaries and verify with `ImageRoundTrip_PreservesChannelOrder`.
3. **DirectML Tiling**: `OnnxDirectMLUpscaler` inspects ONNX input metadata (`Dimensions` and `ElementDataType`) to adapt automatically to fixed (`128x128`) or dynamic (`256x256`) tile sizes and `Float` vs `Float16` tensors.
