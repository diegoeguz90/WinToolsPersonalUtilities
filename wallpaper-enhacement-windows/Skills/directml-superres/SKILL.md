---
name: directml-superres
description: Tiled DirectML ONNX super-resolution and GPU inference patterns for Windows.
---

# DirectML Super-Resolution

- Use `SessionOptions.AppendExecutionProvider_DML(0)` with `EnableMemoryPattern = false` for tiled DirectML execution.
- Inspect `session.InputMetadata` to support both fixed-shape ONNX exports (e.g., `128x128`) and dynamic-shape exports (`256x256`), as well as `Float` and `Float16` tensors.
- Blend overlapping tiles (`16px` overlap) with a 2D feathered linear weight mask to eliminate tile seams.
