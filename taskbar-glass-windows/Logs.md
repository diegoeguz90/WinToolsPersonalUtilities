# Logs.md — Registro de cambios de TaskbarGlass

Historial cronológico de cambios relevantes realizados en `taskbar-glass-windows`.

> Formato recomendado para nuevas entradas: fecha (`YYYY-MM-DD`), versión/commit si aplica, resumen de cambios, archivos afectados y resultado de pruebas.

---

## [2026-12-13] — Ajuste v1.1.0 según feedback visual

### Cambios realizados
- **Transparencia:** valor por defecto ajustado a `20%`; opciones del menú simplificadas a `0%`, `10%` y `20%`.
- **Eliminación de barra flotante redondeada:** se removió `FloatingTaskbar` (`SetWindowRgn` / `DWMWA_WINDOW_CORNER_PREFERENCE`).
- **Ventanas (`Color de la barra de tareas`):** muestrea la franja inferior del fondo de escritorio (`GetTaskbarWallpaperSampleColorRef`) y la mezcla con el tinte activo (`ComputeHarmonizedCaptionColor`) para armonizar la barra de título (`DWMWA_CAPTION_COLOR`, `DWMWA_TEXT_COLOR` y `DWMWA_USE_IMMERSIVE_DARK_MODE`) con la barra de tareas.
- **Eliminación de borde de ventana activa:** se removió `ActiveBorderOverlayForm` y la opción `Resaltar ventana activa` del menú.
- **Iconos del escritorio:** atenuación acotada a `100%`, `75%` y `50%`.

---

## [2026-12-13] — Expansión visual v1.1.0 (barra flotante, DWM Backdrop, borde activo e iconos)

**Checkpoint previo guardado:** tag `taskbar-glass-v1.0-stable` (commit `de4adc9`).

### Cambios realizados
- **Barra de tareas flotante (`FloatingTaskbar`):** soporte para esquinas redondeadas (`14 px`) y márgenes (`16 px` horizontal, `4 px` vertical) mediante `CreateRoundRectRgn` + `SetWindowRgn` sincronizado con `DWMWA_WINDOW_CORNER_PREFERENCE` para mantener el área exterior transparente.
- **Ventanas con DWM Backdrop (`WindowBackdrop`):** soporte para `Mica`, `Acrylic` y `Mica Alt` (`DWMWA_SYSTEMBACKDROP_TYPE`) a ventanas elegibles, con seguimiento en `_modifiedBackdropWindows` para restauración limpia.
- **Resaltar ventana activa (`ActiveWindowHighlight`):** niveles `Border` (`DWMWA_BORDER_COLOR`), `BorderAndCaption` (borde + `DWMWA_CAPTION_COLOR` + `DWMWA_TEXT_COLOR`) y `FocusSpotlight` (añade atenuación al 88 % en ventanas inactivas), restaurando todo automáticamente al cambiar de foco o salir.
- **Iconos del escritorio (`DesktopIconsOpacityPercent`):** localización de `SysListView32` bajo `Progman`/`WorkerW` para ajustar opacidad (`100%`, `50%`, `25%`, `0%`) y restaurarla a `255` al salir.
- **Pruebas y versión:** versión actualizada a `1.1.0` en `TaskbarGlass.csproj`; 2 nuevas pruebas unitarias en `TaskbarGlassTests.cs` (12 pruebas en total).

### Verificación
- `dotnet test TaskbarGlass.sln -c Release --nologo`: 12/12 pruebas superadas.
- `dotnet build TaskbarGlass.sln -c Release --nologo`: compilación correcta (0 advertencias, 0 errores).

---

## [2026-12-13] — Documentación para agentes de IA y reglas del repositorio

### Cambios realizados
- Creación de [Agents.md](Agents.md) con las reglas operativas del proyecto, convenciones de código, comandos de verificación, criterios de pruebas y sincronización con el monorepo `WinToolsPersonalUtilities`.
- Creación de [ARCHITECTURE.md](ARCHITECTURE.md) detallando la arquitectura por capas, P/Invoke de `user32.dll` (`SetWindowCompositionAttribute`, `SetLayeredWindowAttributes`), empaquetado ABGR, ciclo de vida del temporizador de reaplicación y estrategia de pruebas con `ITaskbarNativeApi`.
- Creación de [Logs.md](Logs.md) para trazabilidad de cambios.
- Actualización de [README.md](README.md) para alinear las opciones de transparencia reales del menú (`0%`, `20%`, `35%`, `50%`, `65%`), documentar la ruta de configuración (`%APPDATA%\TaskbarGlass\settings.json`), requisitos y enlaces a la documentación interna.
- Ampliación de [.gitignore](.gitignore) para cubrir artefactos de compilación `.NET`, IDEs (Visual Studio, VS Code, Rider), resultados de pruebas (`TestResults/`, `*.trx`, `*.coverage`), logs y archivos temporales de Windows.

### Verificación
- `dotnet test TaskbarGlass.sln -c Release --nologo`: 10/10 pruebas superadas.

---

## [2026-12-13] — Implementación inicial e integración en la suite (v1.0.0 / Suite v1.3.0)

**Commit de referencia:** `697b707` (*Add TaskbarGlass, clean non-x64 runtimes, and auto-install .NET 8 runtime (v1.3.0)*)

### Cambios realizados
- Creación de la solución `TaskbarGlass.sln` con los proyectos `TaskbarGlass` (`net8.0-windows10.0.22621.0`, WinForms) y `TaskbarGlass.Tests` (xUnit).
- Implementación de `Win32TaskbarApi` e `ITaskbarNativeApi` para localizar `Shell_TrayWnd` y `Shell_SecondaryTrayWnd`, aplicar `SetWindowCompositionAttribute` (`WCA_ACCENT_POLICY`) y ajustar opacidad con `WS_EX_LAYERED` / `SetLayeredWindowAttributes`.
- Implementación de `ColorHelper` (empaquetado ABGR `0xAABBGGRR`, mapeo de `GlassStyle`, guarda `alpha >= 1` en Acrylic, cálculo de `ComputeWindowAlpha` con tope de transparencia al 85%).
- Implementación de `TaskbarGlassService` para aplicar efectos y restaurar limpiamente la barra de tareas.
- Implementación de `TrayApplicationContext` con icono GDI+ en bandeja, menú contextual en español (estilos `Acrylic`/`Blur`/`Clear`, transparencia `0%`/`20%`/`35%`/`50%`/`65%`, tinte `Auto`/`Dark`/`Light`), doble clic para pausar/reanudar, temporizador de reaplicación (`150 ms` por defecto) y suscripción a `DisplaySettingsChanged` / `UserPreferenceChanged`.
- Implementación de `SettingsStore` (`%APPDATA%\TaskbarGlass\settings.json`), `StartupService` (`HKCU\...\Run`) y soporte CLI `--restore` + `Mutex` de instancia única en `Program.cs`.
- Creación de 10 pruebas unitarias en `TaskbarGlassTests.cs` con `FakeTaskbarNativeApi`.
