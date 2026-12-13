# LOGS.md — Historial de Cambios (`ReunionNotesWin`)

Registro cronológico de los cambios implementados en el repositorio.

---

## [1.3.0] — 2026-12-13 — Documentación para Agentes y Repositorio
- Añadido `AGENTS.md` con reglas de arquitectura, compilación y restricciones técnicas.
- Añadido `ARCHITECTURE.md` con el mapa de flujo de datos y servicios.
- Añadido `README.md` con guía de uso, compilación, atajos y configuración.
- Añadido `LOGS.md` para trazabilidad de cambios.
- Añadido `.gitignore` excluyendo `bin/`, `obj/`, `dist/`, modelos `.bin`/`.onnx`, audios `.wav` y configuración local.

## [1.2.1] — 2026-12-13 — Estabilización Visual de la Barra Hardware
- Corregida la deformación de la ventana al expandir y colapsar el panel de notas (`MainWindow.xaml`, `MainWindow.xaml.cs`):
  - Se reemplazó `SizeToContent="Height"` por `SizeToContent="Manual"` con alturas explícitas (`104` px colapsado, `524` px expandido) y ancho fijo (`620` px).
  - Se fijaron anchos en `StatusText` (`165` px), `MuteMicButton` (`92` px), `MuteSystemButton` (`86` px) y `ExpandButton` (`78` px) dentro de un `Grid` raíz de dos filas.
- Re-publicado `dist/ReunionNotesWin.exe`.

## [1.2.0] — 2026-12-13 — Icono Nativo Multi-resolución
- Creado `Assets/app.ico` (16×16, 32×32, 48×48, 64×64, 128×128, 256×256) con estética hardware oscura, barras de audio y LED rojo.
- Integrado `app.ico` en `ReunionNotesWin.csproj` (`<ApplicationIcon>`), `MainWindow.xaml` y el `NotifyIcon` de la bandeja del sistema en `MainWindow.xaml.cs`.
- Publicado ejecutable autocontenido (`win-x64`) en `dist/ReunionNotesWin.exe`.

## [1.1.0] — 2026-12-13 — Renombrado, CUDA, Diarización Neuronal y Gestión de Audio
- Renombrado completo del proyecto, namespaces, UI y ruta de datos a `ReunionNotesWin` (`%LocalAppData%\ReunionNotesWin`).
- Configurado `GpuBackendPreference.Cuda` como predeterminado en `AppSettings.cs` y `WhisperTranscriptionService.cs` (con fallback automático a `Vulkan` y `Cpu`).
- Integrado `org.k2fsa.sherpa.onnx` (`2.0.4`) en `Services/SpeakerDiarizationService.cs` usando `wespeaker_en_voxceleb_resnet34.onnx` para identificar distintas voces remotas (`Remoto 1`, `Remoto 2`, etc.).
- Añadida gestión avanzada de audio en `NotesRepository.cs` y UI:
  - Selector de carpeta de datos personalizable en Ajustes.
  - Política post-transcripción (`KeepSeparateTracks`, `SaveMixedOnly`, `DiscardAfterTranscription`).
  - Botones en Biblioteca para **Guardar audio...** (exportación `.wav` mezclado) y **Descartar audio** conservando texto/resumen.

## [1.0.0] — 2026-12-13 — Versión Inicial
- Creado proyecto WPF `.NET 8` (`x64`) con `NAudio 2.2.1` y `Whisper.net 1.9.1` (runtimes CUDA, Vulkan y CPU).
- Implementado `DualAudioRecorder.cs`: captura simultánea WASAPI Capture (Micrófono) + WASAPI Loopback (Audio PC) sincronizada a 16 kHz / 16-bit Mono PCM, con mute independiente y vúmetros en tiempo real.
- Implementado `WhisperTranscriptionService.cs`: descarga automática de modelos GGML y fusión cronológica de segmentos `Tú (Mic)` vs `Remoto (PC)`.
- Implementado `AiSummaryService.cs`: resúmenes en Markdown con plantillas vía Ollama local, API compatible OpenAI o Google Gemini.
- Implementado `GlobalHotkeyService.cs` (`Ctrl+Shift+R`, `Ctrl+Shift+M`) y bandeja del sistema.
