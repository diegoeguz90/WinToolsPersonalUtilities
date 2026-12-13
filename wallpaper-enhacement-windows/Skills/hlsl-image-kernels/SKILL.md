---
name: hlsl-image-kernels
description: DirectX 12 HLSL compute shader patterns using ComputeSharp.
---

# HLSL Image Kernels (ComputeSharp)

- Keep intermediate GPU textures in `ReadWriteTexture2D<float4>` (`DXGI_FORMAT_R32G32B32A32_FLOAT`) to avoid 8-bit quantization between passes.
- Always clamp coordinates with `Hlsl.Clamp` on texture reads near image boundaries.
- Dispose intermediate `ReadWriteTexture2D` allocations promptly with `using` blocks to keep VRAM usage low on 4K/5K/6K images.
