# Lecciones Aprendidas — Wallpaper4x (Windows Nativo)

Este documento resume los aprendizajes técnicos, hallazgos de calidad de imagen y decisiones de arquitectura obtenidos al portar **Wallpaper4x** desde macOS (SwiftUI + Metal + CoreML) a Windows nativo (**WPF + DirectX 12 HLSL + DirectML ONNX**).

---

## 1. Equivalencia de Stack GPU (macOS → Windows)

| Capa | macOS | Windows Nativo |
| :--- | :--- | :--- |
| **Interfaz** | SwiftUI | WPF (.NET 8, `net8.0-windows`) |
| **Compute Shaders** | Metal Shading Language (`.rgba16Float`) | DirectX 12 HLSL vía `ComputeSharp` (`ReadWriteTexture2D<float4>`) |
| **IA Super-Resolución** | CoreML (`MLComputeUnits.all`) | ONNX Runtime DirectML (`AppendExecutionProvider_DML`) |
| **Segmentación Bokeh** | Apple Vision (`VNGenerateForegroundInstanceMaskRequest`) | `RMBG-1.4` ONNX vía DirectML (+ fallback GPU) |
| **Pantallas y Fondo** | `NSScreen` + `NSWorkspace` | `EnumDisplaySettings` + `SystemParametersInfo(SPI_SETDESKWALLPAPER)` |

---

## 2. Hallazgos Críticos de Calidad de Imagen

Durante las pruebas comparativas contra macOS aparecieron artefactos (ruido en esquinas/degradados oscuros, halos y punteado en Bokeh). Estas fueron las causas raíz y sus soluciones:

### A. Bloques JPEG en esquinas y degradados planos
- **Problema**: Un filtro bilateral 5×5 con radio espacial corto (`1.6`) limpia ruido fino, pero deja intactos los bloques macro de compresión JPEG (8×8) en esquinas oscuras, que luego **Real-ESRGAN x4** amplifica como manchas.
- **Solución**:
  - Ampliar `BilateralDenoiseShader` a **7×7** (`spatialSigma = 2.2`) en GPU.
  - Aplicar doble pasada de limpieza (al igual que macOS): **pre-upscale** sobre la imagen 1x y **post-upscale** sobre el resultado 4x antes de aplicar nitidez.
  - Activar `AntiBandingGrain = 0.015f` por defecto para suavizar bandas de cuantización de 8 bits en degradados.

### B. Punteado (*stipple noise*) y halos en Bokeh a 4K/5K
- **Problema**:
  1. Escalar el radio del Bokeh a 4K/5K sobre el buffer a resolución completa hace que un kernel discreto deje punteado en las esquinas.
  2. Desenfocar los píxeles del sujeto junto con el fondo provoca un **halo brillante/oscuro** alrededor de la silueta en *AI Subject Bokeh*.
- **Solución**:
  - **Downsampling 4× + 96 muestras Vogel** (`DslrBokehDiskShader`) seguido de reescalado Lanczos-3, logrando discos ópticos cremosos, cero punteado y hasta 10× más velocidad en GPU.
  - **Muestreo consciente de máscara (`excludeForeground`)** + **interpolación bilineal de máscara** en `BokehCompositeShader`: los píxeles del sujeto tienen peso mínimo durante el desenfoque del fondo, eliminando por completo el halo alrededor del personaje.

### C. Ruido y halos en Contrast-Adaptive Sharpening (CAS)
- **Problema**: Un `noiseGate` bajo (`0.015..0.06`) afilaba micro-ruido en cielos/fondos planos, y la falta de protección en altos contrastes generaba halos en lineart.
- **Solución**: Alinear la fórmula HLSL con `MetalImageEngine`:
  - `noiseGate = SmoothStep(0.03, 0.10, maxRange)`
  - `haloGuard = 1.0 - SmoothStep(0.40, 0.95, range)`
  - Normalizar `amp` respecto a `maxRGB` y usar `peak = -1.0 / Lerp(7.5, 3.0, sharpness / 1.5)`.

### D. Artefactos en cuadrícula por Clarity espaciado
- **Problema**: Muestrear 9 puntos saltando píxeles (`dx, dy ∈ {-2, 0, 2}`) para el *unsharp mask* generaba patrones en rejilla sobre texturas finas.
- **Solución**: Reemplazarlo por una convolución **Gaussiana densa 5×5** (`sigma = 1.4`).

### E. Orden del pipeline y mezcla de tiles ONNX
- **Orden óptimo**: `PreClean → Upscale 4x → PostClean (Despeckle + Bilateral) → Optical Bokeh → Clarity & Tono → CAS → Anti-Banding Grain → Fit`.
- **Bordes en DirectML**: En `OnnxDirectMLUpscaler`, solo se atenúan los bordes de cada tile que tienen un tile vecino (`hasLeft`, `hasTop`, `hasRight`, `hasBottom`), evitando caída de peso en los bordes reales de la imagen.

---

## 3. Reglas Técnicas de Windows

1. **Orden de canales**: WPF `PixelFormats.Bgra32` usa bytes `BGRA`, mientras que `ComputeSharp.Rgba32` usa `RGBA`. La conversión explícita en `FilterPipeline` se verifica con `ImageRoundTrip_PreservesChannelOrder`.
2. **Publicación autocontenida**: `Scripts/build_app.ps1` ejecuta `dotnet test` (8/8 tests en GPU) y publica un único `.exe` en `publish\Wallpaper4x.exe`. Si la app está abierta, Windows bloquea la sobrescritura del `.exe`.
3. **CLI headless**: Al ser `WinExe`, `App.OnStartup` usa `AttachConsole(-1)` cuando recibe `--cli` o `--help` para operar desde terminal o agentes de IA sin abrir la GUI.
