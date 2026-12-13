# Agents.md — WinToolsPersonalUtilities Monorepo Guide

Este documento define la arquitectura, convenciones y reglas operativas para agentes de IA y desarrolladores que trabajen en `WinToolsPersonalUtilities`.

---

## 1. Visión general del repositorio

`WinToolsPersonalUtilities` es un **monorepo** de utilidades personales nativas para **Windows 10/11 (x64)** construidas en **.NET 8 / C#** (WPF y WinForms), centralizadas por un lanzador global (`WinToolsLauncher`) y empaquetadas en un único instalador de **Inno Setup 6** (`installer/WinToolsSuite.iss`).

### Estructura principal

| Ruta | Proyecto / Rol | Solución / Archivo clave | Salida en suite (`dist/WinToolsSuite`) |
| --- | --- | --- | --- |
| `launcher/WinToolsLauncher/` | Centro de mando y lanzador global | `WinToolsLauncher.csproj` | `WinToolsLauncher.exe` |
| `installer/` | Script del instalador Inno Setup 6 | `WinToolsSuite.iss` | `dist/WinToolsPersonalUtilities-Setup-vX.Y.Z.exe` |
| `build_release.ps1` | Script maestro de pruebas, build y empaquetado | `build_release.ps1` | `dist/WinToolsSuite/` |
| `concentracion-pomodoro-windows/` | Temporizador Pomodoro + bloqueador (`hosts`/Firewall) | `PomodoroGlass.sln` | `apps/PomodoroGlass/` (`PomodoroGlass.exe` + `PomodoroGlass.Service.exe`) |
| `mantenimiento-windows/` | Limpieza y mantenimiento del sistema | `CleanWin.sln` | `apps/CleanWin/` (`CleanWin.exe` + `cli/CleanWin.CLI.exe`) |
| `reunion-notes-windows/` | Grabación dual, Whisper local y resúmenes IA | `ReunionNotesWin.csproj` | `apps/ReunionNotesWin/` (`ReunionNotesWin.exe`) |
| `smart-notch-windows/` | Dynamic Island / Notch nativo para Windows 11 | `SmartNotch.sln` | `apps/SmartNotch/` (`SmartNotch.exe`) |
| `taskbar-glass-windows/` | Efecto vidrio esmerilado en barra de tareas | `TaskbarGlass.sln` | `apps/TaskbarGlass/` (`TaskbarGlass.exe`) |
| `wallpaper-enhacement-windows/` | Escalado IA DirectML (4x) y filtros HLSL | `Wallpaper4x.sln` | `apps/Wallpaper4x/` (`Wallpaper4x.exe`) |

> Algunas herramientas tienen su propia documentación interna (por ejemplo, `wallpaper-enhacement-windows/Agents.md`, `wallpaper-enhacement-windows/Logs.md`, y `README.md` por proyecto). Consúltala antes de modificar su lógica interna.

---

## 2. Reglas de arquitectura y sincronización

### Checklist obligatorio al agregar o renombrar una herramienta
Si agregas una nueva app o cambias el ejecutable/ruta de una existente, **debes actualizar los 5 puntos siguientes de forma coordinada**:

1. **Catálogo del lanzador** — `launcher/WinToolsLauncher/Services/AppDiscoveryService.cs`:
   - Agrega un `ToolApp` en `CreateCatalog()` con `Id`, `Name`, `Description`, `ExeRelativePath` (`apps\<App>\<Exe>.exe`), `ProcessName`, `AccentHex`, `IconGlyph` (glifo de *Segoe MDL2 Assets*) y `DevSearchSubPaths` para ejecución en modo desarrollo.
2. **Script de release** — `build_release.ps1`:
   - Si tiene proyecto de pruebas, añade `dotnet test <Solución> -c Release --nologo` en la fase `[1/5]`.
   - Añade `dotnet publish ... -c Release -r win-x64 --self-contained $SelfContainedFlag -p:Version=$Version -o (Join-Path $SuiteDir "apps\<App>") --nologo` en la fase `[4/5]`.
   - Si la herramienta incluye un servicio o CLI auxiliar (como `PomodoroGlass.Service` o `CleanWin.CLI`), publícalo también dentro de su carpeta correspondiente en `apps\<App>\`.
3. **Instalador** — `installer/WinToolsSuite.iss`:
   - Agrega el acceso directo en `[Icons]` (`Name: "{group}\<App>"; Filename: "{app}\apps\<App>\<Exe>.exe"`).
4. **Documentación** — `README.md`, `Agents.md` y `Logs.md`:
   - Registra la nueva herramienta en `README.md` y `Agents.md`, y anota el cambio en `Logs.md`.
5. **Control de versión** (mantener sincronizados en los 3 archivos):
   - `build_release.ps1` (`[string]$Version = "X.Y.Z"`)
   - `launcher/WinToolsLauncher/WinToolsLauncher.csproj` (`<Version>X.Y.Z</Version>`)
   - `installer/WinToolsSuite.iss` (`#define AppVersion "X.Y.Z"`)

### Reglas de compilación, runtimes e instalador
- **Plataforma objetivo:** `win-x64` sobre **.NET 8** (`net8.0-windows` / `net8.0-windows10.0.22621.0`).
- **Limpieza de runtimes:** `build_release.ps1` elimina automáticamente de `dist/WinToolsSuite` cualquier carpeta dentro de `runtimes\` que corresponda a otras plataformas o arquitecturas (`linux-*`, `osx-*`, `android-*`, `ios-*`, `maccatalyst-*`, `tvos-*`, `browser*`, `win-arm64`, `win-x86`). Mantén intacto este paso para evitar instaladores inflados.
- **Dependencia de .NET 8:** Por defecto `build_release.ps1` publica con `--self-contained false`. `WinToolsSuite.iss` detecta `{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*` y, si falta, descarga e instala silenciosamente `windowsdesktop-runtime-win-x64.exe` desde `aka.ms/dotnet/8.0/`.
- **Instalación por usuario:** El instalador usa `PrivilegesRequired=lowest` e instala en `{localappdata}\Programs\WinToolsPersonalUtilities`. No asumas permisos de administrador durante la instalación base.

### Actualizaciones OTA (`UpdateService`)
- `launcher/WinToolsLauncher/Services/UpdateService.cs` consulta la API de **GitHub Releases** (`/repos/diegoeguz90/WinToolsPersonalUtilities/releases/latest`), no los commits de `main`.
- Para que los usuarios reciban una actualización desde el lanzador, debe existir un Release publicado en GitHub con el tag `vX.Y.Z` y el instalador `.exe` adjunto como asset.

---

## 3. Comandos de verificación recomendados

```powershell
# Compilar, correr todas las pruebas unitarias y generar el instalador
powershell -ExecutionPolicy Bypass -File .\build_release.ps1

# Instalación silenciosa local para validar el paquete generado
Start-Process -FilePath ".\dist\WinToolsPersonalUtilities-Setup-v1.3.0.exe" `
  -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS /NORESTART" -Wait
```

---

## 4. Convenciones de Git y archivos ignorados

- **Nunca commitear:** artefactos de compilación (`bin/`, `obj/`, `dist/`, `publish/`), modelos IA/Whisper pesados (`*.onnx`, `*.bin`, `*.gguf`, `*.pt`), logs (`*.log`) ni secretos locales (`.env`, `appsettings.Local.json`).
- **Idioma:** La documentación de usuario, mensajes de UI del lanzador e instalador están en español; los identificadores de código en C# siguen convenciones estándar en inglés (PascalCase / camelCase).
- **Registro de cambios:** Cada cambio relevante, integración de herramienta o nueva versión debe quedar documentado en `Logs.md`.
