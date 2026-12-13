# Logs.md — Wallpaper4x Windows Engineering Log

## 2026-12-12 — Initial Native Windows Port (DirectX 12 + DirectML)
- Scaffolded `Wallpaper4x.sln` with `Wallpaper4x.Core`, `Wallpaper4x.App` (WPF Dark Studio + `--cli`), and `Wallpaper4x.Tests` (xUnit).
- Ported Metal compute kernels (`despeckleFlatRegions`, `contrastAdaptiveSharpen`, `bilateralDenoise`, `antiBandingGrain`, `OpticalBokeh`, `Lanczos3`) to DirectX 12 HLSL via `ComputeSharp 3.2.0`.
- Ported CoreML super-resolution & Vision segmentation to `Microsoft.ML.OnnxRuntime.DirectML 1.24.4` with automatic tile-size & FP16/FP32 detection (`RealESRGAN-x4v3`, `RealESRGAN-x4plus`, `RMBG-1.4`).
- Ported `MetalInpainter` multi-scale pyramid + harmonic diffusion + PatchMatch to `DirectXInpainter` in HLSL.
- Added Win32 `EnumDisplaySettings` monitor detection and `SystemParametersInfo(SPI_SETDESKWALLPAPER)` wallpaper application.
