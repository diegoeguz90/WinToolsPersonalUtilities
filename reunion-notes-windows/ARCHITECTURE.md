# ARCHITECTURE.md — Guía Técnica para Agentes de IA

Mapa rápido de la arquitectura, flujo de datos, contratos internos y puntos de extensión de `ReunionNotesWin`.

---

## 1. Flujo de Datos End-to-End

```text
[Micrófono WASAPI] ──┐
                     ├─► DualAudioRecorder (16kHz Mono PCM16 + Stopwatch sync)
[PC Loopback WASAPI]─┘      │
                            ├─► {id}_mic.wav
                            └─► {id}_sys.wav
                                    │
                                    ▼
                     WhisperTranscriptionService (CUDA → Vulkan → CPU)
                            ├─► Segmentos Mic ("Tú (Mic)")
                            └─► Segmentos Sys ("Remoto (PC)")
                                    │
                                    ▼ (si EnableSpeakerDiarization)
                     SpeakerDiarizationService (Sherpa-ONNX WeSpeaker)
                            └─► Etiqueta "Remoto 1", "Remoto 2", ...
                                    │
                                    ▼
                     Fusión cronológica por Start/End → RecordingNote.Segments
                                    │
                                    ├─► NotesRepository.ApplyAudioRetentionPolicy()
                                    └─► AiSummaryService (Ollama / OpenAI / Gemini)
```

---

## 2. Detalles Críticos de Implementación

### Sincronización de Audio Dual (`Services/DualAudioRecorder.cs`)
- `WasapiLoopbackCapture` solo dispara `DataAvailable` cuando Windows reproduce sonido activo. Si hay silencio, no llegan paquetes.
- Para evitar que `_sys.wav` quede más corto y desincronizado respecto a `_mic.wav`, `WriteSynchronizedAudio()` compara `samplesWritten` contra `_stopwatch.Elapsed.TotalSeconds * 16000` e inserta ceros (silencio) cuando la brecha supera 100 ms.
- El resampling se hace 100% en código administrado (`MultiChannelToMonoSampleProvider` → `WdlResamplingSampleProvider(16000)` → `SampleToWaveProvider16`) sin depender de códecs externos de Media Foundation.
- El mute (`IsMicMuted`, `IsSystemMuted`) limpia el buffer de salida con `Array.Clear` antes de escribir en el WAV, manteniendo la longitud exacta.

### Backends de Whisper y CUDA (`Services/WhisperTranscriptionService.cs`)
- Paquetes instalados: `Whisper.net`, `Whisper.net.Runtime` (CPU), `Whisper.net.Runtime.Vulkan`, `Whisper.net.Runtime.Cuda`.
- `ConfigureLibraryOrder()` ajusta `RuntimeOptions.RuntimeLibraryOrder` antes de instanciar `WhisperFactory.FromPath()`.
- **Nota sobre CUDA en Windows:** `ggml-cuda-whisper.dll` requiere que el usuario tenga instalado **NVIDIA CUDA Toolkit 12.x** (`cublas64_12.dll`, `cudart64_12.dll`) en el sistema. Si no está presente, `Whisper.net` cae automáticamente al siguiente backend disponible (**Vulkan** en GPUs NVIDIA/AMD/Intel).

### Diarización Neuronal (`Services/SpeakerDiarizationService.cs`)
- Usa `SherpaOnnx.SpeakerEmbeddingExtractor` + `SpeakerEmbeddingManager`.
- Modelo: `wespeaker_en_voxceleb_resnet34.onnx` descargado bajo demanda a `{DataDirectory}\models\`.
- Solo procesa segmentos `!IsLocalUser` con duración `>= 0.45s` (máximo 12s por segmento). Umbral de similitud coseno: `0.50f`.

### Persistencia y Políticas de Audio (`Services/NotesRepository.cs`)
- Configuración global: `%LocalAppData%\ReunionNotesWin\settings.json`.
- Notas: `{DataDirectory}\notes\{id}.json`.
- Audios: `{DataDirectory}\audio\{id}_mic.wav`, `{id}_sys.wav`, `{id}_mix.wav`.
- `ApplyAudioRetentionPolicy()` ejecuta tras finalizar la transcripción:
  - `KeepSeparateTracks`: conserva `_mic.wav` y `_sys.wav`.
  - `SaveMixedOnly`: mezcla ambos en `{id}_mix.wav` (suma saturada a `Int16`) y borra las pistas individuales.
  - `DiscardAfterTranscription`: elimina todos los `.wav` de la nota.

---

## 3. Puntos de Extensión Frecuentes
- **Añadir nueva plantilla de resumen:** Agregar nombre en `AiSummaryService.AvailableTemplates` y su prompt en `BuildSystemPrompt()`.
- **Añadir nuevo proveedor IA:** Agregar valor a `AiProviderType` en `Models/AppSettings.cs`, implementar su método HTTP en `AiSummaryService.GenerateSummaryAsync()`, y actualizar `AiProviderCombo_SelectionChanged()` en `MainWindow.xaml.cs`.
- **Añadir atajos globales:** Registrar nuevo ID y tecla virtual en `GlobalHotkeyService.cs` y suscribirse en `MainWindow_Loaded()`.
