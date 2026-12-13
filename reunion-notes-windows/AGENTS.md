# AGENTS.md — Reglas del Repositorio (`ReunionNotesWin`)

Este documento define las reglas, convenciones y restricciones técnicas que cualquier agente de IA o desarrollador debe respetar al trabajar en este repositorio.

---

## 1. Identidad y Alcance del Proyecto
- **Nombre oficial:** `ReunionNotesWin` (nunca usar nombres de marcas comerciales externas en código, UI, namespaces, carpetas ni documentación).
- **Plataforma objetivo:** Windows x64 (`net8.0-windows`, `PlatformTarget=x64`, WPF + `UseWindowsForms=true` solo para `NotifyIcon` y `FolderBrowserDialog`).
- **Principio central:** Todo el flujo principal (grabación dual WASAPI, transcripción Whisper GPU/CPU, diarización neuronal Sherpa-ONNX y almacenamiento) funciona **100% local**, con soporte opcional para APIs externas de IA en resúmenes.

---

## 2. Reglas de Compilación y Entorno
- **Comandos estándar de verificación:**
  - Compilación rápida: `dotnet build ReunionNotesWin.csproj -c Debug`
  - Compilación Release: `dotnet build ReunionNotesWin.csproj -c Release`
  - Publicación autocontenida (`.exe` listo en `dist/`):
    ```powershell
    dotnet publish ReunionNotesWin.csproj -c Release -r win-x64 --self-contained true -o dist
    ```
- **Regla de verificación:** Ningún cambio en `.cs`, `.xaml` o `.csproj` se considera terminado sin verificar `dotnet build` con **0 errores y 0 advertencias**.
- **Versiones de paquetes críticas:**
  - `NAudio` debe mantenerse en `2.2.1` (versiones `3.x` requieren `net9.0` y rompen `net8.0-windows`).
  - `Whisper.net` (`1.9.1`) y `org.k2fsa.sherpa.onnx` (`2.0.4`) incluyen binarios nativos x64. No activar `PublishSingleFile` sin probar la carga de `ggml-*-whisper.dll` y `sherpa-onnx-c-api.dll`.

---

## 3. Reglas Técnicas por Capa

### 3.1 `.csproj` y `ImplicitUsings`
- En `ReunionNotesWin.csproj`, `<UseWindowsForms>true</UseWindowsForms>` se usa únicamente para `NotifyIcon` y `FolderBrowserDialog`.
- **Obligatorio mantener:**
  ```xml
  <Using Remove="System.Windows.Forms" />
  <Using Remove="System.Drawing" />
  ```
  Sin estas líneas, `Application`, `Color`, `MessageBox`, `Clipboard` y `SaveFileDialog` colisionan con WPF. En código C#, usar siempre alias explícitos (`using WinForms = System.Windows.Forms;`, `using Drawing = System.Drawing;`).

### 3.2 Captura de Audio (`Services/DualAudioRecorder.cs`)
- Ambas pistas (`_mic.wav` y `_sys.wav`) **deben** grabarse en formato **16 kHz, 16-bit, Mono PCM** (formato nativo requerido por Whisper y Sherpa-ONNX).
- Mantener la sincronización por reloj (`Stopwatch`) con relleno de silencio en `WasapiLoopbackCapture` (Windows no emite paquetes loopback cuando no hay audio reproduciéndose).
- El **Mute** (`IsMicMuted` / `IsSystemMuted`) debe escribir ceros en el archivo correspondiente sin detener el reloj ni desincronizar las pistas.

### 3.3 Transcripción y GPU (`Services/WhisperTranscriptionService.cs`)
- Priorizar `Cuda` → `Vulkan` → `Cpu` según `AppSettings.GpuBackend`.
- `RuntimeOptions.RuntimeLibraryOrder` solo surte efecto **antes** de la primera carga de `WhisperFactory`.
- Filtrar archivos de puro silencio (`HasAudibleSignal`) antes de invocar Whisper para evitar alucinaciones y ahorrar GPU.

### 3.4 Diarización Neuronal (`Services/SpeakerDiarizationService.cs`)
- Usar `SherpaOnnx.SpeakerEmbeddingExtractor` con `wespeaker_en_voxceleb_resnet34.onnx` sobre los segmentos de `sys.wav` (`!IsLocalUser`).
- Intentar proveedor `"cuda"` primero cuando `GpuBackend` es `Cuda` o `Auto`, con fallback silencioso a `"cpu"`.
- No bloquear el hilo de UI; ejecutar extracción de embeddings en `Task.Run`.

### 3.5 Interfaz de Usuario (`MainWindow.xaml` / `MainWindow.xaml.cs`)
- Mantener **ancho fijo** (`Width="620"`, `MinWidth="620"`, `MaxWidth="620"`) y **alturas explícitas** (`CollapsedWindowHeight` / `ExpandedWindowHeight` con `SizeToContent="Manual"`). No volver a `SizeToContent="Height"` con `AllowsTransparency="True"`, ya que provoca deformaciones al expandir/colapsar.
- Los controles de la barra superior (`StatusText`, `MuteMicButton`, `MuteSystemButton`, `ExpandButton`) deben conservar anchos fijos para evitar desplazamientos laterales al cambiar de estado.

### 3.6 Datos y Privacidad
- Nunca guardar claves API (`AiApiKey`), grabaciones (`.wav`), notas (`.json`) ni modelos descargados (`.bin`, `.onnx`) dentro del repositorio. Todo dato de usuario debe residir en `AppSettings.DataDirectory` (por defecto `%LocalAppData%\ReunionNotesWin`).
