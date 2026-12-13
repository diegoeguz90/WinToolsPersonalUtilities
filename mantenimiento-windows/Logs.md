# Logs.md — Historial de cambios (`mantenimiento-windows` / CleanWin)

Registro cronológico de cambios relevantes en el subproyecto **CleanWin** (`mantenimiento-windows/`).

---

## [2026-12-13] — Documentación para agentes de IA y guía del repositorio

### Añadido
- `Agents.md`: Reglas de arquitectura, invariantes de seguridad (`PathGuard`, *Dry Run*, Papelera por defecto, UAC bajo demanda), convenciones de código .NET 8, comandos de verificación y guía de integración con el monorepo `WinToolsPersonalUtilities`.
- `Logs.md`: Historial de cambios del subproyecto.
- `Artefactos/CLI_REFERENCE.md`: Referencia detallada de comandos, opciones, salidas `--json` y códigos de retorno de `cleanwin.exe`.

### Actualizado
- `README.md`: Ampliado con estructura del repositorio, enlaces a la documentación técnica (`Agents.md`, `Logs.md`, `Artefactos/`), tabla de comandos CLI y nota de integración con `WinToolsPersonalUtilities`.
- `.gitignore`: Ampliado con patrones estándar para .NET 8, Visual Studio, VS Code, Rider, reportes de cobertura, logs y archivos temporales de Windows.

---

## [Base del repositorio] — Commit inicial del monorepo (`6f490b7`)

### Implementado
- **`CleanWin.Core` (`net8.0-windows`):**
  - Modelos: `ScanCategory`, `FileNode`, `ScanConfig`, `DiskSpaceInfo`, `InstalledAppInfo`, `StartupItem`.
  - Seguridad: `PathGuard` con normalización de rutas, resolución de symlinks/junctions y bloqueo de rutas críticas del sistema y directorios personales sensibles.
  - Servicios: `DiskSpaceService` (NTFS + `SHQueryRecycleBin`), `ScannerService` (escaneo concurrente por categorías), `CleanerService` (*Dry Run* y envío a Papelera por defecto), `UninstallerService` (registro HKLM/HKCU, detección de restos y UAC bajo demanda), `HealthService` (inicio, `winget`, cachés `uv`/`npm`/`NuGet`, DNS), `PermissionService`, `SoundService` y `ByteFormatter`.
- **`CleanWin.App` (WPF Windows 11):**
  - Interfaz con backdrop Mica (`Windows11ThemeHelper`), soporte automático claro/oscuro, `Segoe Fluent Icons`, barra de progreso en tiempo real, árbol expandible de 3 estados y modal de confirmación *Dry Run*.
- **`CleanWin.CLI` (`cleanwin.exe`):**
  - Comandos `status`, `scan`, `clean`, `apps`, `inspect`, `uninstall`, `health` con soporte `--json` y *Dry Run* por defecto.
- **`CleanWin.Core.Tests` (xUnit):**
  - 19 pruebas unitarias cubriendo `PathGuardTests`, `ScannerServiceTests`, `CleanerServiceTests`, `UninstallerServiceTests` y `HealthServiceTests`.
- **Scripts y artefactos iniciales:**
  - `scripts/build_app.ps1`, `scripts/generate_icon.ps1`, `Artefactos/ARCHITECTURE.md` y `Artefactos/SECURITY_MODEL.md`.
