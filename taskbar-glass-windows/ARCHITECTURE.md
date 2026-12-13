# ARCHITECTURE.md — Arquitectura Técnica de TaskbarGlass

Este documento describe el diseño interno, flujo de ejecución, APIs Win32 utilizadas y decisiones de implementación de **TaskbarGlass** para facilitar el mantenimiento por agentes de IA y desarrolladores.

---

## 1. Visión general de la arquitectura

TaskbarGlass sigue una arquitectura en capas ligeras sin dependencias externas de NuGet en el proyecto principal:

```text
Program.cs (CLI --restore + Mutex instancia única)
   │
   ▼
TrayApplicationContext (WinForms ApplicationContext: NotifyIcon, menú, Timer, SystemEvents)
   │
   ├──► SettingsStore / GlassSettings (%APPDATA%\TaskbarGlass\settings.json)
   ├──► StartupService (Registro HKCU\...\Run)
   └──► TaskbarGlassService (lógica de aplicación y restauración)
           │
           ├──► ColorHelper (cálculo de ABGR, AccentState y alpha de ventana)
           └──► ITaskbarNativeApi ──► Win32TaskbarApi (P/Invoke user32.dll + Registro)
```

---

## 2. Flujo de arranque y ciclo de vida (`Program.cs`)

1. Instancia `Win32TaskbarApi` y `TaskbarGlassService`.
2. **Modo CLI `--restore`:** Si `args` contiene `--restore` (case-insensitive), llama a `service.Restore()` y termina inmediatamente sin adquirir el mutex ni iniciar WinForms.
3. **Instancia única:** Crea un `Mutex` nombrado `"TaskbarGlass_SingleInstance_Mutex"`. Si ya existe otra instancia, sale silenciosamente.
4. Carga la configuración con `SettingsStore.Load()`.
5. Inicia el loop de mensajes WinForms con `Application.Run(new TrayApplicationContext(service, settings))`.

---

## 3. Integración Win32 (`Native/Win32TaskbarApi.cs`)

### Descubrimiento de barras de tareas
`FindTaskbarWindows()` recolecta los `HWND` de todas las barras activas:
- Barra principal: `FindWindow("Shell_TrayWnd", null)`.
- Barras en monitores secundarios: `EnumWindows` filtrando por `GetClassName == "Shell_SecondaryTrayWnd"`.

### Composición de vidrio (`SetWindowCompositionAttribute`)
Usa la API no documentada pero estándar de Windows `SetWindowCompositionAttribute` en `user32.dll` con `WCA_ACCENT_POLICY = 19` y la estructura `AccentPolicy`:

| `GlassStyle` | `AccentState` | Valor | Notas |
| --- | --- | --- | --- |
| `Acrylic` | `ACCENT_ENABLE_ACRYLICBLURBEHIND` | `4` | Requiere `alpha >= 1` en `GradientColor` (si es `0`, Windows lo ignora o lo vuelve opaco). |
| `Blur` | `ACCENT_ENABLE_BLURBEHIND` | `3` | Desenfoque clásico sin ruido acrílico. |
| `Clear` | `ACCENT_ENABLE_TRANSPARENTGRADIENT` | `2` | Tinte transparente sin desenfoque. |
| *(Restaurar)* | `ACCENT_DISABLED` | `0` | Con `gradientColor = 0` y `accentFlags = 0`. |

- `AccentFlags` se envía como `2` al aplicar efectos y `0` al restaurar.
- `GradientColor` usa orden **ABGR little-endian** (`0xAABBGGRR`), empaquetado por `ColorHelper.PackAbgr`.
- Memoria no administrada: `AccentPolicy` se copia con `Marshal.AllocHGlobal` / `Marshal.StructureToPtr` y se libera siempre en `finally` con `Marshal.FreeHGlobal`.

### Opacidad adicional por capas (`SetWindowOpacity`)
Además de `SetWindowCompositionAttribute`, `TaskbarGlassService.Apply` ajusta el estilo extendido `WS_EX_LAYERED` (`0x00080000`) y llama a `SetLayeredWindowAttributes(..., LWA_ALPHA)`:
- `ColorHelper.ComputeWindowAlpha(int transparencyPercent)` limita `transparencyPercent` al rango `[0, 85]` para evitar que la barra quede completamente invisible e inutilizable, calculando `round((100 - clamped) * 255.0 / 100.0)`.
- Cuando `alpha == 255` (por ejemplo en `Restore()`), restaura `LWA_ALPHA` a `255` y limpia el bit `WS_EX_LAYERED` de `GWL_EXSTYLE`.

### Barra flotante (`SetTaskbarFloatingRegion`)
Usa `GetWindowRect`, `CreateRoundRectRgn` (`gdi32.dll`) y `SetWindowRgn` (`user32.dll`) sobre `Shell_TrayWnd` y `Shell_SecondaryTrayWnd` cuando `FloatingTaskbar = true` (márgenes por defecto `10 px` horizontal, `3 px` vertical, radio `12 px`). Si `SetWindowRgn` falla, libera la región con `DeleteObject`; en caso exitoso, Windows asume la propiedad del handle. Al desactivar o ejecutar `Restore()`, llama a `SetWindowRgn(hwnd, nint.Zero, true)` para devolver la barra rectangular completa.

### DWM Backdrop y borde de ventana activa (`dwmapi.dll`)
- `SetWindowBackdrop`: invoca `DwmSetWindowAttribute` con `DWMWA_SYSTEMBACKDROP_TYPE (38)` (`0 = Auto`, `2 = Mica`, `3 = Acrylic`, `4 = MicaAlt`) sobre ventanas elegibles (`FindEligibleAppWindows()`, excluyendo barras del shell, `Progman`, `WorkerW`, ventanas minimizadas o `WS_EX_TOOLWINDOW`). `TaskbarGlassService` guarda los handles modificados en `_modifiedBackdropWindows` para revertirlos a `0` al desactivar o restaurar.
- `SetWindowBorderColor`: invoca `DwmSetWindowAttribute` con `DWMWA_BORDER_COLOR (34)` usando `COLORREF` (`0x00BBGGRR`, empaquetado por `ColorHelper.PackColorRef`) sobre `GetForegroundAppWindow()`. Cuando cambia la ventana activa, se desactiva la opción o se llama a `Restore()`, el borde anterior se restablece a `DWMWA_COLOR_DEFAULT (0xFFFFFFFF)`.

### Opacidad de iconos del escritorio (`FindDesktopIconsWindow`)
Localiza `SysListView32` dentro de `SHELLDLL_DefView` (bajo `Progman` o `WorkerW`) y aplica `SetWindowOpacity` (`WS_EX_LAYERED` + `LWA_ALPHA`). Al salir o restaurar, restablece alpha a `255` y remueve `WS_EX_LAYERED`.

### Detección de tema del sistema (`IsSystemLightTheme`)
Lee `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\SystemUsesLightTheme`:
- `1` -> tema claro (`RGB(242, 244, 248)`).
- `0` o ausente/error -> tema oscuro (`RGB(22, 24, 28)`).

---

## 4. Temporizador de reaplicación y eventos del sistema (`TrayApplicationContext.cs`)

Windows 11 (Explorer / DWM) restablece periódicamente los atributos de composición de `Shell_TrayWnd` al cambiar de ventana enfocada, abrir el menú Inicio, cambiar resolución o modificar el tema. Para contrarrestarlo:

- **`_refreshTimer` (`System.Windows.Forms.Timer`):** Reaplica `service.Apply(_settings)` cada `RefreshIntervalMs` ms (por defecto `150` ms, limitado al rango `[50, 2000]`). Solo corre mientras `_settings.Enabled == true`.
- **`SystemEvents.DisplaySettingsChanged`:** Reaplica al conectar/desconectar monitores o cambiar resolución.
- **`SystemEvents.UserPreferenceChanged`:** Reaplica cuando `Category` es `General` o `Color` (cambio de tema claro/oscuro o color de énfasis).
- **Limpieza en `ExitApplication()` y `Dispose(bool)`:** Detiene el timer, desuscribe `SystemEvents`, ejecuta `_service.Restore()`, oculta y libera `_notifyIcon` y `_trayIcon`.
- **Icono de bandeja (`CreateGlassIcon`):** Dibujado en memoria con GDI+ (`32x32` ARGB) y convertido mediante `bmp.GetHicon()`, liberando el handle nativo con `DestroyIcon(nint)`.

---

## 5. Configuración y persistencia (`Models/GlassSettings.cs`)

Ubicación: `%APPDATA%\TaskbarGlass\settings.json`.

Valores por defecto:
- `Style`: `GlassStyle.Acrylic`
- `OpacityPercent`: `35` (opciones en menú: `0`, `20`, `35`, `50`, `65`)
- `Tint`: `TintMode.Auto`
- `Enabled`: `true`
- `RefreshIntervalMs`: `150`

Si el archivo no existe o contiene JSON inválido, `SettingsStore.Load` retorna `new GlassSettings()` sin lanzar excepciones. `SettingsStore.Save` crea el directorio padre si no existe y serializa los enums como texto (`JsonStringEnumConverter`, `WriteIndented = true`).

---

## 6. Inicio con Windows (`Services/StartupService.cs`)

Escribe o elimina la entrada `"TaskbarGlass"` en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` apuntando a `"<Environment.ProcessPath>"`. No requiere privilegios de administrador.

---

## 7. Estrategia de pruebas (`TaskbarGlass.Tests`)

Las pruebas unitarias (`TaskbarGlassTests.cs`) no tocan `user32.dll` ni el Registro real:
- `FakeTaskbarNativeApi` implementa `ITaskbarNativeApi` en memoria para verificar llamadas a `SetAccentPolicy` y `SetWindowOpacity` sobre múltiples handles simulados.
- `SettingsStore` se prueba usando directorios temporales en `Path.GetTempPath()` con limpieza garantizada en `finally`.
