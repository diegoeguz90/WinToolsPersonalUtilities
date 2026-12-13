# Wallpaper4x — Native Windows AI Super-Resolution & Bokeh Studio

**Wallpaper4x** is a native Windows **WPF + DirectX 12 + DirectML** application engineered to take full advantage of your GPU (NVIDIA RTX, AMD Radeon, Intel Arc) to upscale images up to **4x resolution** (Real-ESRGAN ONNX), apply optical **Bokeh** and HLSL enhancement filters, erase unwanted objects on the GPU, and adapt images into maximum-quality desktop wallpapers.

It is also **agent-friendly**: it ships with a headless `--cli` mode, `Agents.md`, `Logs.md`, and reusable `Skills/` playbooks so AI coding agents can operate, extend, and invoke the pipeline autonomously.

---

## Key Features

- **4x AI Super-Resolution (DirectML GPU + ONNX Runtime)**
  - Runs **Real-ESRGAN** ONNX models (`RealESRGAN-x4v3`, `RealESRGAN-x4plus`, plus custom `.onnx` imports) accelerated on your GPU via **DirectML**.
  - Overlapping tile inference (`128×128` or `256×256` tiles with 2D feathered blending) for seamless 4K/5K/6K/8K outputs without running out of VRAM.
  - Built-in **AI Model Manager** to download and cache `.onnx` models in `%LOCALAPPDATA%\Wallpaper4x\Models\`.
- **Custom DirectX 12 HLSL Compute Shaders (Zero-Dependency GPU Mode)**
  - Compiled HLSL shaders via **ComputeSharp** executing in `float4` GPU VRAM:
    - **Despeckle (`DespeckleFlatRegionsShader`)**: Removes 1px JPEG/compression dots on flat regions without blurring lineart.
    - **Contrast-Adaptive Sharpening (`ContrastAdaptiveSharpenShader`)**: Noise-gated edge sharpening.
    - **5×5 Edge-Preserving Bilateral Denoise (`BilateralDenoiseShader`)** & **Anti-Banding Film Grain (`AntiBandingGrainShader`)**.
    - **Separable Lanczos-3 Resampling** (`LanczosHorizontalShader` + `LanczosVerticalShader`).
- **Optical Bokeh & Tone Suite**
  - **AI Subject Bokeh**: Uses `RMBG-1.4` (DirectML GPU) with a GPU saliency fallback to isolate the foreground subject and apply creamy optical disc/ring bokeh to the background.
  - **Radial Focus** (click-to-focus) & **Tilt-Shift** Bokeh, plus Clarity, Vibrance, Contrast, Warmth, and Vignette.
- **Smart Eraser (DirectX 12 GPU Inpainting)**
  - Multi-scale pyramid + harmonic diffusion + PatchMatch inpainting running 100% locally on DirectX 12 GPU.
- **Wallpaper Adaptation & Direct Apply**
  - Auto-detects connected Windows monitors (`EnumDisplaySettings` physical pixel resolution) plus 1440p/4K/5K/6K/Ultrawide presets.
  - Fit modes: **Fill Screen (Smart Crop)**, **Bokeh Ambient Pad (No Crop)**, **Fit Inside**, and **Original Scaled**.
  - Exports **PNG**, **16-bit LZW TIFF**, **JPEG (98%)**, or **BMP**, or applies directly as Windows desktop wallpaper (`SystemParametersInfo`).

---

## Build, Test & Package

### Requirements
- Windows 10 / 11 (x64) with DirectX 12 compatible GPU
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Run Unit Tests
```powershell
dotnet test Wallpaper4x.sln
```

### Run the Studio GUI
```powershell
dotnet run --project src/Wallpaper4x.App/Wallpaper4x.App.csproj -c Release
```

### Build Standalone `.exe`
```powershell
./Scripts/build_app.ps1
```

---

## Agent-Friendly Headless CLI Mode

AI agents or scripts can invoke `Wallpaper4x.exe` directly without launching the GUI:

```powershell
.\publish\Wallpaper4x.exe --cli `
  --input C:\path\to\image.jpg `
  --output C:\path\to\wallpaper.png `
  --scale 4 `
  --engine auto `
  --denoise low `
  --sharpness 0.55 `
  --clarity 0.20 `
  --bokeh radial `
  --fit fill `
  --set-wallpaper
```
