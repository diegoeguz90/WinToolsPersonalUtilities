# Logs.md — Registro de cambios de WinToolsPersonalUtilities

Historial cronológico de cambios, integraciones y versiones de la suite.

---

## 2026-12-13 — Documentación para agentes de IA y mantenimiento del repo
- Creado `Agents.md` en la raíz con el mapa del monorepo, reglas de sincronización al añadir herramientas, convenciones de build/runtimes, funcionamiento de `UpdateService` y comandos de verificación.
- Creado `Logs.md` con el historial completo desde el commit inicial hasta `v1.3.0`.
- Actualizado `README.md` con la descripción completa de las 6 herramientas, requisitos de primer uso, instrucciones de compilación y estructura del proyecto.
- Ampliado `.gitignore` para excluir modelos IA/Whisper pesados (`*.onnx`, `*.bin`, `*.gguf`, `*.pt`, `*.pth`, `*.safetensors`), paquetes NuGet locales, salidas de Inno Setup y archivos de secretos locales.

---

## 2026-12-13 — `v1.3.0` (`697b707`) — TaskbarGlass, limpieza de runtimes y .NET 8 automático
- **Integración de `taskbar-glass-windows` (`TaskbarGlass`):**
  - Añadida al catálogo de `AppDiscoveryService.cs`, pruebas (`TaskbarGlass.sln`: 10/10 superadas) y publicación en `build_release.ps1`, más acceso directo en `WinToolsSuite.iss`.
- **Detección e instalación de .NET 8 Desktop Runtime (x64):**
  - Añadida verificación de `{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*` en `WinToolsSuite.iss` con descarga e instalación silenciosa automática desde `aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe` cuando no está presente (tanto en modo asistente como `/VERYSILENT`).
- **Limpieza de runtimes no-Windows/no-x64:**
  - `build_release.ps1` elimina carpetas `linux-*`, `osx-*`, `android-*`, `ios-*`, `maccatalyst-*`, `tvos-*`, `browser*`, `win-arm64` y `win-x86` dentro de `runtimes\`, reduciendo el instalador de **283,36 MB** a **152,67 MB**.
- **Versionado:** Bump a `1.3.0` en `WinToolsLauncher.csproj`, `build_release.ps1` y `WinToolsSuite.iss`.

---

## 2026-12-13 — `v1.2.0` (`dcecd59`) — Integración de PomodoroGlass
- Integrada la herramienta `concentracion-pomodoro-windows` (`PomodoroGlass.sln`: `PomodoroGlass.App` + `PomodoroGlass.Service`) en `AppDiscoveryService.cs`, `build_release.ps1`, `WinToolsSuite.iss` y `README.md`.
- Añadida la ejecución de `PomodoroGlass.Tests` (15/15 superadas) al flujo de `build_release.ps1`.
- **Versionado:** Bump a `1.2.0`.

---

## 2026-12-13 — `v1.1.0` (`e195aee`) — Integración de ReunionNotesWin
- Integrada la herramienta `reunion-notes-windows` (`ReunionNotesWin.csproj`) en `AppDiscoveryService.cs`, `build_release.ps1`, `WinToolsSuite.iss` y `README.md`.
- **Versionado:** Bump a `1.1.0`.

---

## 2026-12-12 — `v1.0.0` (`050db9a`, `6b67cd8`) — Lanzador global e instalador unificado
- Creado `launcher/WinToolsLauncher` ("WinTools Command Center") con detección de estado/procesos (`AppDiscoveryService`) y comprobación de actualizaciones vía GitHub Releases (`UpdateService`).
- Creado `build_release.ps1` e `installer/WinToolsSuite.iss` para compilar y empaquetar `CleanWin`, `SmartNotch` y `Wallpaper4x`.
- Añadido icono multi-resolución `AppIcon.ico` para el lanzador y el instalador (`6b67cd8`).

---

## 2026-12-12 — Commit inicial (`6f490b7`)
- Inicializado el monorepo `WinToolsPersonalUtilities` con `mantenimiento-windows` (`CleanWin`), `smart-notch-windows` (`SmartNotch`) y `wallpaper-enhacement-windows` (`Wallpaper4x`).
