# ReunionNotesWin

Aplicación nativa para Windows (WPF / .NET 8 x64) con interfaz flotante minimalista estilo hardware para grabar reuniones, llamadas y notas de voz, transcribirlas localmente con **Whisper (GPU/CPU)**, identificar hablantes con **Sherpa-ONNX** y generar resúmenes estructurados con **IA local o por API**.

---

## Características Principales

- **Captura Dual WASAPI (Micrófono + Audio Interno PC):**
  - Graba simultáneamente tu micrófono y la salida de audio del sistema (`WasapiLoopbackCapture`) en pistas sincronizadas a 16 kHz / 16-bit Mono PCM.
  - Botones dedicados de **Mute Mic** y **Mute PC** en tiempo real con vúmetros LED.
- **Transcripción Local Acelerada por GPU (`Whisper.net`):**
  - Soporta **CUDA**, **Vulkan** y **CPU** (`Cuda → Vulkan → Cpu`).
  - Descarga automática de modelos GGML (`Tiny`, `Base`, `Small`, `Medium`, `LargeV3Turbo`).
  - Detección automática de idioma o selección manual (`es`, `en`, `pt`, `fr`, `de`).
- **Identificación de Hablantes:**
  - Separación física entre **`Tú (Mic)`** y el audio remoto.
  - Diarización neuronal local (`Sherpa-ONNX` + `wespeaker_en_voxceleb_resnet34.onnx`) para distinguir distintas voces remotas (`Remoto 1`, `Remoto 2`, etc.).
- **Resúmenes con IA (Local o API):**
  - **Ollama** local (`http://localhost:11434`), endpoints **compatibles con OpenAI** (LM Studio, OpenAI, Groq, OpenRouter) o **Google Gemini API**.
  - Plantillas integradas: *Reunión General*, *Resumen Ejecutivo + Tareas*, *Nota de Voz / Ideas*, *Entrevista / 1-a-1* y *Clase / Conferencia*.
- **Control Total de Archivos y Exportación:**
  - Carpeta de datos configurable.
  - Política automática post-transcripción: conservar pistas separadas, unir en un único `.wav` mezclado o descartar el audio conservando solo el texto.
  - Exportación a **Markdown (`.md`)**, **Texto (`.txt`)** y **Audio (`.wav`)**.
- **Atajos Globales y Bandeja del Sistema:**
  - `Ctrl + Shift + R`: Grabar / Detener.
  - `Ctrl + Shift + M`: Silenciar / Activar Micrófono.

---

## Requisitos

- **Sistema Operativo:** Windows 10 / 11 (x64).
- **GPU (recomendado):**
  - **NVIDIA:** funciona automáticamente vía **Vulkan** con el driver gráfico estándar, o vía **CUDA** si tienes instalado **NVIDIA CUDA Toolkit 12.x**.
  - **AMD / Intel:** aceleración por GPU vía **Vulkan**, con fallback automático a CPU.
- **Para compilar desde código:** .NET 8 SDK (`net8.0-windows`).
- **Para resúmenes locales (opcional):** [Ollama](https://ollama.com/) o LM Studio corriendo localmente.

---

## Compilación y Ejecución

```powershell
# Ejecutar en modo desarrollo
dotnet run --project ReunionNotesWin.csproj

# Compilar Release
dotnet build ReunionNotesWin.csproj -c Release

# Publicar ejecutable independiente (.exe) en dist\
dotnet publish ReunionNotesWin.csproj -c Release -r win-x64 --self-contained true -o dist
```

El ejecutable publicado se genera en `dist\ReunionNotesWin.exe`.

---

## Estructura del Repositorio

```text
├── Assets/
│   └── app.ico                          # Icono multi-resolución de la aplicación
├── Models/
│   ├── AppSettings.cs                   # Configuración persistente y enums
│   └── RecordingNote.cs                 # Modelo de nota, segmentos y rutas de audio
├── Services/
│   ├── DualAudioRecorder.cs             # Motor WASAPI Capture + Loopback + Resampling 16kHz
│   ├── WhisperTranscriptionService.cs   # Descarga de modelos y transcripción GPU/CPU
│   ├── SpeakerDiarizationService.cs     # Diarización neuronal Sherpa-ONNX (WeSpeaker)
│   ├── AiSummaryService.cs              # Resúmenes vía Ollama / OpenAI / Gemini
│   ├── NotesRepository.cs               # Persistencia JSON, mezcla WAV y exportación
│   └── GlobalHotkeyService.cs           # Registro de atajos globales Win32
├── App.xaml / App.xaml.cs               # Recursos visuales y estilos oscuros
├── MainWindow.xaml / MainWindow.xaml.cs # Widget flotante, panel de notas y tray icon
└── ReunionNotesWin.csproj               # Proyecto .NET 8 WPF x64
```
