# Agents.md — Guía para Agentes de IA (`smart-notch-windows`)

Este documento define la arquitectura interna, invariantes, convenciones y flujo de verificación para agentes de IA y desarrolladores que trabajen en `SmartNotch` dentro del monorepo `WinToolsPersonalUtilities`.

> **Contexto de monorepo:** Consulta también [../AGENTS.md](../AGENTS.md) para reglas globales de suite, empaquetado (`build_release.ps1`), instalador (`WinToolsSuite.iss`) y lanzador (`WinToolsLauncher`). Si cambias el nombre del ejecutable, rutas de salida o agregas utilidades auxiliares, debes sincronizar los puntos descritos allí.

---

## 1. Propósito y Stack Tecnológico

`SmartNotch` es una utilidad nativa de escritorio para **Windows 10/11 (x64)** que implementa una **Isla Dinámica** flotante en el borde superior central de la pantalla sin robar foco a la ventana activa.

- **Framework / TFM:** `.NET 8` (`net8.0-windows10.0.22621.0`), `OutputType: WinExe`, `Nullable` e `ImplicitUsings` habilitados.
- **UI:** WPF (`UseWPF=true`) + WinForms (`UseWindowsForms=true`, usado únicamente para `NotifyIcon` / `ContextMenuStrip` y enumeración de pantallas `Screen.AllScreens`).
- **APIs nativas:**
  - **WinRT:** `GlobalSystemMediaTransportControlsSessionManager` (SMTC en `MusicController`) y `Windows.ApplicationModel.DataTransfer.Clipboard` (`ClipboardManager`).
  - **Win32 P/Invoke (`Core/NativeMethods.cs`):** `GetWindowLongPtr`/`SetWindowLongPtr`, `SetWindowPos`, `RegisterHotKey`/`UnregisterHotKey`, `MonitorFromPoint`, `GetDpiForMonitor` (`shcore.dll`), `GetSystemTimes` y `GlobalMemoryStatusEx` (`kernel32.dll`).
- **Testing:** `xUnit` (`2.9.2`) en `SmartNotch.Tests`. `SmartNotch.csproj` expone miembros `internal` mediante `InternalsVisibleTo("SmartNotch.Tests")`.

---

## 2. Arquitectura del Proyecto

| Ruta | Responsabilidad principal |
| --- | --- |
| `SmartNotch/App.xaml.cs` | Punto de entrada: instancia única (`Mutex` `"SmartNotch.Windows11.SingleInstance"`), `NotifyIcon`, hotkey global (`Ctrl+Shift+I`, `HotkeyId = 9001`), ciclo de vida de `NotchViewModel` y `NotchWindowController`. |
| `SmartNotch/Core/NotchViewModel.cs` | Estado central (`IsExpanded`, `IsPinned`, `IsHovering`, `IsDragTargeted`, `ActiveModule`, `EnabledModules`, `ScreenDisplayMode`, `HoverDelay`, `LaunchAtLogin`), orquestación de managers y persistencia JSON/Registro. |
| `SmartNotch/Core/NotchWindowController.cs` | Administra instancias de `NotchWindow` según `ScreenDisplayMode` (`PrimaryScreen` o `AllScreens`) y responde a `SystemEvents.DisplaySettingsChanged`. |
| `SmartNotch/Core/NotchGeometry.cs` | `NotchMetrics`, `NotchSize` y `NotchRect`: cálculo puro (en DIPs) del tamaño colapsado (`192x32` + alas `44`), expandido (`572x212` + `ShadowPadding = 24`) y centrado superior por monitor/DPI. |
| `SmartNotch/Core/NotchModule.cs` | Enum `NotchModuleID` (`Music`, `Shelf`, `Clipboard`, `Timer`, `System`), títulos, glifos *Segoe Fluent Icons* y `ScreenDisplayMode`. |
| `SmartNotch/Core/NativeMethods.cs` | Constantes y P/Invoke Win32 (`WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`, `HWND_TOPMOST`, DPI y métricas de sistema). |
| `SmartNotch/Core/ObservableObject.cs` | Base `INotifyPropertyChanged` con `SetProperty`. |
| `SmartNotch/Managers/MusicController.cs` | Integración SMTC para reproducción multimedia y metadatos. |
| `SmartNotch/Managers/ShelfManager.cs` | Almacenamiento temporal de archivos/carpetas y bytes arrastrados (`%LOCALAPPDATA%\SmartNotch\Shelf\`) con deduplicación de nombres. |
| `SmartNotch/Managers/ClipboardManager.cs` | Monitoreo e historial de texto e imágenes del portapapeles. |
| `SmartNotch/Managers/TimerManager.cs` | Temporizador con presets, cuenta regresiva (`StepTick` testeable) y evento `TimerCompleted`. |
| `SmartNotch/Managers/SystemMonitorManager.cs` | Muestreo de CPU, RAM y SSD con umbrales de alerta configurables. |
| `SmartNotch/Managers/NotificationManager.cs` | Notificaciones con fallback al globo del `NotifyIcon`. |
| `SmartNotch/Views/` | `NotchWindow.xaml(.cs)`, `SettingsWindow.xaml(.cs)` y vistas por módulo (`MediaPlayerView`, `ShelfView`, `ClipboardView`, `TimerView`, `SystemMonitorView`). |
| `SmartNotch.Tests/` | Pruebas unitarias (`NotchGeometryTests`, `NotchViewModelTests`, `ManagersTests`). |

---

## 3. Invariantes y Reglas de Desarrollo

1. **No robar foco ni aparecer en `Alt+Tab`:**
   - `NotchWindow` debe mantener los estilos extendidos `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` y `Topmost`. No introduzcas llamadas a `Activate()` o `Focus()` sobre `NotchWindow` que roben foco a la aplicación activa del usuario.
2. **Soporte Multi-Monitor y DPI:**
   - Toda la lógica geométrica debe pasar por `NotchMetrics.WindowRectForScreen(physicalBounds, dpiScale, ...)` para convertir píxeles físicos a DIPs de WPF. Mantén `NotchMetrics` puro (sin dependencias de `Window` o UI) para que siga siendo testeable en `NotchGeometryTests`.
3. **Invariantes de `NotchViewModel`:**
   - **Nunca deshabilitar el último módulo:** `SetModuleEnabled(..., false)` debe impedir dejar `EnabledModules` vacío.
   - **Límites de `HoverDelay`:** acotado con `Math.Clamp(value, 0.05, 0.60)`.
   - **Comportamiento de `Pin`:** mientras `IsPinned == true`, `CollapseIfUnpinned()` no debe colapsar la isla.
   - **Alas activas (`HasActiveWings`):** reflejan actividad en módulos habilitados (`Music` con pista, `Timer` corriendo/finalizado, `Shelf` con elementos o `System` con alerta).
4. **Aislamiento de persistencia en pruebas:**
   - `NotchViewModel` y `ShelfManager` aceptan rutas opcionales en su constructor (`settingsPath`, `shelfDirectory`). En pruebas unitarias, pasa siempre rutas en `Path.GetTempPath()` y límpialas en `Dispose()` para no modificar `%LOCALAPPDATA%\SmartNotch` ni el registro `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
5. **Gestión de recursos y suscripciones:**
   - Todo evento estático o recurso nativo (`SystemEvents.DisplaySettingsChanged`, `RegisterHotKey`, `NotifyIcon`, `Mutex`, timers) debe liberarse correctamente en `Dispose()` / `OnExit()`.
6. **Checklist al agregar un nuevo módulo (`NotchModuleID`):**
   1. Añadir el valor al enum `NotchModuleID` y sus extensiones (`GetTitle`, `GetGlyph`) en `Core/NotchModule.cs`.
   2. Crear su manager en `Managers/` (implementando `IDisposable` si usa timers/hooks) e instanciarlo en `NotchViewModel`.
   3. Actualizar `NotchSettingsDto`, `HasActiveWings`, `StartManagersAsync` y `Dispose` en `NotchViewModel.cs` si aplica.
   4. Crear su vista en `Views/` y conectarla en `NotchWindow.xaml(.cs)` y `SettingsWindow.xaml(.cs)`.
   5. Agregar pruebas unitarias en `SmartNotch.Tests/`.

---

## 4. Convenciones de Código, Idioma y Git

- **Idioma:**
  - Identificadores C#, nombres de clases, métodos y pruebas en **inglés** (`PascalCase` / `camelCase`).
  - Textos visibles de UI, documentación (`README.md`, `Agents.md`, `Logs.md`) y comentarios descriptivos en **español**.
- **Git y archivos ignorados:**
  - **Nunca commitear:** `bin/`, `obj/`, `publish/`, `dist/`, `.vs/`, `TestResults/`, `*.log`, secretos locales ni archivos de usuario.
  - **Registro de cambios:** Documenta cada cambio funcional, corrección o refactor relevante en [Logs.md](Logs.md).

---

## 5. Comandos de Verificación

Ejecutar desde `smart-notch-windows/`:

```powershell
# Compilar solución en Release
dotnet build SmartNotch.sln -c Release --nologo

# Ejecutar todas las pruebas unitarias
dotnet test SmartNotch.sln -c Release --nologo

# Publicar binario win-x64 (como lo hace build_release.ps1 en la raíz)
dotnet publish SmartNotch\SmartNotch.csproj -c Release -r win-x64 --self-contained false --nologo
```
