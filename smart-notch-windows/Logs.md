# Logs.md — Historial de Cambios (`smart-notch-windows`)

Registro cronológico de cambios relevantes realizados en `SmartNotch`.

---

## [2026-12-13] — Documentación para agentes de IA y mejoras de configuración

### Cambios realizados
- **`Agents.md`**: Creada guía técnica y operativa para agentes de IA con arquitectura del proyecto, invariantes de `NotchViewModel`/`NotchMetrics`, reglas Win32/WPF (no robar foco, DPI multi-monitor), checklist de nuevos módulos y comandos de verificación.
- **`Logs.md`**: Inicializado el registro cronológico de cambios del proyecto.
- **`README.md`**: Ampliado con tabla de atajos de uso, rutas de persistencia local (`%LOCALAPPDATA%\SmartNotch\` y clave de inicio en Registro), estructura de carpetas y enlaces a `Agents.md` y `Logs.md`.
- **`.gitignore`**: Ampliado para cubrir salidas de compilación/publicación (`bin/`, `obj/`, `publish/`, `dist/`), artefactos de pruebas (`TestResults/`, `*.trx`, `*.coverage`), configuraciones de IDE (`.vs/`, `.vscode/`, `.idea/`) y archivos locales/temporales (`*.log`, `.env`, `appsettings.Local.json`).

### Verificación
- `dotnet test SmartNotch.sln -c Release --nologo`: **8/8 pruebas superadas** (`NotchGeometryTests`, `NotchViewModelTests`, `ManagersTests`).

---

## [2026-12-12] — Implementación inicial de SmartNotch (`v1.0.0`)

### Cambios realizados
- Commit inicial (`6f490b7`) dentro del monorepo `WinToolsPersonalUtilities`.
- Implementada la ventana flotante sin foco (`NotchWindow`, `NotchWindowController`, `NotchGeometry`) con soporte multi-monitor y escalado DPI por monitor.
- Implementados los 5 módulos principales en `Managers/` y `Views/`:
  - `MusicController` (integración SMTC de Windows).
  - `ShelfManager` (bandeja Drag & Drop persistente con deduplicación).
  - `ClipboardManager` (historial de texto e imágenes).
  - `TimerManager` (cuenta regresiva con presets y alertas).
  - `SystemMonitorManager` (monitoreo de CPU, RAM y SSD con umbrales).
- Agregada suite de pruebas unitarias `SmartNotch.Tests` con cobertura para geometría/DPI, `NotchViewModel` y managers.
