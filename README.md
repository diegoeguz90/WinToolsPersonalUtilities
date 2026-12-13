# WinToolsPersonalUtilities

Monorepo central de utilidades personales nativas para **Windows 10 / 11 (x64)** construidas con **.NET 8 / C#** (WPF y WinForms), unificadas bajo **WinTools Command Center** (`WinToolsLauncher`) y un instalador único de Inno Setup 6.

---

## Herramientas incluidas

| Carpeta | Aplicación | Descripción |
| --- | --- | --- |
| `concentracion-pomodoro-windows/` | **PomodoroGlass** (`PomodoroGlass.sln`) | Temporizador Pomodoro en bandeja del sistema con bloqueador de dominios (`hosts` + Firewall). |
| `mantenimiento-windows/` | **CleanWin** (`CleanWin.sln`) | Limpieza segura, análisis de disco y salud del sistema (GUI + CLI). |
| `reunion-notes-windows/` | **ReunionNotesWin** (`ReunionNotesWin.csproj`) | Grabación dual de audio, transcripción local con Whisper, diarización y resúmenes con IA. |
| `smart-notch-windows/` | **SmartNotch** (`SmartNotch.sln`) | Dynamic Island / Notch inteligente nativo para Windows 11. |
| `taskbar-glass-windows/` | **TaskbarGlass** (`TaskbarGlass.sln`) | Efecto vidrio esmerilado (*Acrylic / Blur / Clear*) para la barra de tareas de Windows 11. |
| `wallpaper-enhacement-windows/` | **Wallpaper4x** (`Wallpaper4x.sln`) | Escalado de imágenes 4x con DirectML, filtros HLSL e inpainting GPU. |

Además, la suite incluye:
- **`launcher/WinToolsLauncher/`**: Centro de mando global para abrir/detener herramientas, ver su estado y buscar nuevas versiones en GitHub Releases.
- **`installer/WinToolsSuite.iss`**: Script de Inno Setup 6 que empaqueta toda la suite e instala automáticamente `.NET 8.0 Desktop Runtime (x64)` si no está presente en el equipo.

---

## Instalación y requisitos de primer uso

- **Sistema operativo:** Windows 10 / 11 (64 bits).
- **Instalación:** El instalador (`WinToolsPersonalUtilities-Setup-vX.Y.Z.exe`) se instala por usuario en `%LOCALAPPDATA%\Programs\WinToolsPersonalUtilities` sin requerir permisos de administrador. Si falta **Microsoft .NET 8.0 Desktop Runtime (x64)**, el asistente lo descarga e instala automáticamente una sola vez.
- **Notas de primer uso por herramienta:**
  - **PomodoroGlass:** El temporizador funciona de inmediato; para habilitar el bloqueo de dominios se debe autorizar la instalación del servicio `PomodoroGlass.Service` con permisos de administrador desde su pestaña *Ajustes*.
  - **Wallpaper4x:** El escalado IA requiere descargar un modelo Real-ESRGAN ONNX desde su gestor interno (*AI Models*).
  - **ReunionNotesWin:** Los resúmenes IA requieren **Ollama** local (`http://localhost:11434`) o una API Key compatible con OpenAI en sus ajustes.

---

## Compilación y empaquetado

Requisitos de desarrollo:
- **.NET 8 SDK**
- **Inno Setup 6** (`ISCC.exe`) para generar el instalador `.exe`

```powershell
# Ejecutar pruebas unitarias, compilar todas las apps, limpiar runtimes no-x64 y generar el instalador
powershell -ExecutionPolicy Bypass -File .\build_release.ps1

# Opciones disponibles:
#   -Version "1.3.0"   Versión del paquete generado
#   -SelfContained     Publicar cada app como self-contained
#   -SkipTests         Omitir pruebas unitarias
```

El instalador resultante se genera en `dist\WinToolsPersonalUtilities-Setup-v<Version>.exe`.

---

## Documentación para desarrollo y agentes de IA

- **[Agents.md](Agents.md)**: Mapa del repositorio, reglas de sincronización al añadir herramientas, convenciones de compilación y verificación.
- **[Logs.md](Logs.md)**: Registro cronológico de cambios y versiones de la suite.
