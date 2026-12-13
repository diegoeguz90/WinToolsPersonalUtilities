# Agents.md — Guía para Agentes de IA (`mantenimiento-windows` / CleanWin)

Este documento define las reglas de arquitectura, seguridad, compilación y convenciones operativas para agentes de IA y desarrolladores que trabajen en **CleanWin** (`mantenimiento-windows/`).

> **Contexto de monorepo:** Este proyecto forma parte de `WinToolsPersonalUtilities`. Consulta también `../AGENTS.md` para reglas globales de empaquetado (`build_release.ps1`), instalador (`installer/WinToolsSuite.iss`) y versionado de la suite.

---

## 1. Visión general y estructura del proyecto

**CleanWin** es una utilidad nativa para **Windows 11 (x64)** escrita en **C# / .NET 8** (`net8.0-windows`) para diagnóstico de almacenamiento, limpieza granular segura, desinstalación con detección de restos y salud del sistema.

| Ruta | Proyecto / Rol | Tipo / Salida |
| --- | --- | --- |
| `CleanWin.sln` | Solución principal | Agrupa `src/*` y `tests/*` |
| `src/CleanWin.Core/` | Biblioteca de dominio, modelos, servicios y seguridad | `CleanWin.Core.dll` (sin dependencias de UI) |
| `src/CleanWin.App/` | Interfaz gráfica WPF (Windows 11 + backdrop Mica) | `CleanWin.exe` |
| `src/CleanWin.CLI/` | Interfaz de línea de comandos *agent-friendly* (`--json`) | `cleanwin.exe` |
| `tests/CleanWin.Core.Tests/` | Pruebas unitarias con xUnit | `CleanWin.Core.Tests.dll` |
| `scripts/build_app.ps1` | Script de build local (ícono + tests + publish) | `dist/CleanWin/` y `dist/CleanWin/cli/` |
| `scripts/generate_icon.ps1` | Generador programático del ícono `AppIcon.ico` | `src/CleanWin.App/Resources/AppIcon.ico` |
| `Artefactos/` | Documentación técnica de diseño (`ARCHITECTURE.md`, `SECURITY_MODEL.md`, `CLI_REFERENCE.md`) | Documentación interna |

---

## 2. Reglas de arquitectura y límites de módulos

1. **Separación estricta de capas (`CleanWin.Core` agnóstico de UI):**
   - Toda la lógica de negocio, escaneo, limpieza, desinstalación, salud del sistema y validación de rutas vive en `CleanWin.Core`.
   - **Prohibido** referenciar WPF (`System.Windows`, `PresentationFramework`, etc.) dentro de `CleanWin.Core` o `CleanWin.CLI`.
   - Cualquier nueva capacidad debe implementarse en `CleanWin.Core` y exponerse tanto en `CleanWin.App` (vía `MainViewModel`) como en `CleanWin.CLI` cuando aplique.

2. **Invariantes de seguridad (`PathGuard` y *Dry Run*):**
   - **Nunca omitir `PathGuard`:** Toda operación de escaneo o borrado debe validar las rutas mediante `PathGuard` (normalización, resolución de symlinks/junctions y bloqueo de rutas críticas del sistema y carpetas personales sensibles).
   - **Escáner de solo lectura:** `ScannerService` nunca debe modificar ni eliminar archivos.
   - **Categorías sensibles desmarcadas por defecto:** `Downloads`, `InstalledApps`, `AppData` y `WindowsUpdate` (`ScanCategoryExtensions.IsSensitive`), así como archivos grandes por encima del umbral configurado, deben permanecer desmarcados por defecto.
   - **Dry Run y Papelera por defecto:** `CleanerService` y `UninstallerService` no ejecutan borrados destructivos sin confirmación explícita (modal *Dry Run* en UI o `--confirm` en CLI) y envían a la Papelera de reciclaje salvo que el usuario elija borrado permanente (`--permanent`).
   - **Elevación UAC bajo demanda:** Cuando se requieran permisos de administrador, usar elevación nativa (`Verb = "runas"`) bajo demanda; nunca almacenar credenciales ni deshabilitar controles de acceso.

3. **Convenciones de código (.NET 8 / C#):**
   - Target framework: `net8.0-windows`, con `<Nullable>enable</Nullable>` e `<ImplicitUsings>enable</ImplicitUsings>`.
   - **Idioma:** Identificadores de código, nombres de tipos/métodos y docstrings XML en **inglés** (`PascalCase` / `camelCase`). Textos visibles al usuario (UI WPF, mensajes de CLI, ayuda) y documentación del repositorio en **español**.
   - Mantener compatibilidad con Windows 11 (p. ej. `Windows11ThemeHelper` para Mica con `dwmapi.dll` y `Segoe Fluent Icons`).

---

## 3. Flujo de trabajo para agentes de IA

### Antes de editar
- Lee `Artefactos/ARCHITECTURE.md` y `Artefactos/SECURITY_MODEL.md` si vas a tocar servicios de `CleanWin.Core` o reglas de rutas.
- Si modificas contratos de CLI, revisa `src/CleanWin.CLI/Program.cs` y `Artefactos/CLI_REFERENCE.md`.

### Verificación obligatoria tras cambios
Ejecuta siempre las pruebas unitarias después de modificar código en `src/` o `tests/`:

```powershell
dotnet test CleanWin.sln -c Release --nologo
```

Para validar la compilación completa y generación de binarios (GUI + CLI + ícono):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build_app.ps1
```

> Las pruebas en `CleanWin.Core.Tests` usan directorios temporales aislados; **nunca** escribas pruebas que toquen rutas reales del usuario (`%USERPROFILE%`, `C:\Windows`, etc.).

### Integración con la suite `WinToolsPersonalUtilities`
En el release global (`../build_release.ps1`):
- `CleanWin.App` se publica en `dist/WinToolsSuite/apps/CleanWin/CleanWin.exe`.
- `CleanWin.CLI` se publica en `dist/WinToolsSuite/apps/CleanWin/cli/cleanwin.exe`.
Si agregas archivos de contenido o recursos requeridos en runtime, asegúrate de que se copien correctamente en `dotnet publish`.

---

## 4. Documentación y control de cambios

- **`Logs.md`:** Registra aquí cada cambio relevante de funcionalidad, corrección de seguridad, refactorización o actualización de documentación.
- **`Artefactos/`:** Mantén actualizados `ARCHITECTURE.md`, `SECURITY_MODEL.md` y `CLI_REFERENCE.md` cuando cambie la arquitectura, el modelo de seguridad o los comandos/flags de `cleanwin`.
- **No commitear:** Artefactos generados (`bin/`, `obj/`, `dist/`, `TestResults/`), logs (`*.log`), archivos temporales ni configuraciones locales de IDE.
