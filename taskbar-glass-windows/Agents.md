# Agents.md — TaskbarGlass (`taskbar-glass-windows`)

Guía operativa y reglas del repositorio para agentes de IA y desarrolladores que trabajen en **TaskbarGlass**, parte del monorepo `WinToolsPersonalUtilities`.

> Consulta también el [Agents.md del monorepo](../AGENTS.md) para reglas globales de compilación, lanzador (`WinToolsLauncher`), instalador (`WinToolsSuite.iss`) y versionado de la suite.

---

## 1. Propósito del proyecto

`TaskbarGlass` es una utilidad ligera y portable de bandeja del sistema (*system tray*) para **Windows 11 (x64)** en **.NET 8 / C# (WinForms)** que aplica efectos de composición nativos (*Acrylic*, *Blur*, *Clear*) y opacidad por capas sobre las barras de tareas nativa (`Shell_TrayWnd` y `Shell_SecondaryTrayWnd`), restaurándolas limpiamente al salir o al invocar `--restore`.

---

## 2. Estructura del repositorio

| Ruta | Responsabilidad |
| --- | --- |
| `TaskbarGlass.sln` | Solución principal (.NET 8) con la app y las pruebas. |
| `TaskbarGlass/TaskbarGlass.csproj` | Proyecto WinExe (`net8.0-windows10.0.22621.0`, `UseWindowsForms=true`, `InternalsVisibleTo` para `TaskbarGlass.Tests`). |
| `TaskbarGlass/Program.cs` | Punto de entrada: soporta `--restore`, garantiza instancia única mediante `Mutex` (`TaskbarGlass_SingleInstance_Mutex`) e inicia `TrayApplicationContext`. |
| `TaskbarGlass/TrayApplicationContext.cs` | Icono en bandeja generado por GDI+, menú contextual, temporizador de reaplicación (`_refreshTimer`) y suscripción a `SystemEvents`. |
| `TaskbarGlass/Models/GlassSettings.cs` | Enums `GlassStyle`, `TintMode`, modelo `GlassSettings` y persistencia JSON en `SettingsStore` (`%APPDATA%\TaskbarGlass\settings.json`). |
| `TaskbarGlass/Native/Win32TaskbarApi.cs` | Interfaz `ITaskbarNativeApi`, enumeración `AccentState`, structs P/Invoke y `Win32TaskbarApi` (`user32.dll` + Registro de Windows). |
| `TaskbarGlass/Services/TaskbarGlassService.cs` | Orquestador de aplicación (`Apply`) y restauración (`Restore`) desacoplado mediante `ITaskbarNativeApi`. |
| `TaskbarGlass/Services/ColorHelper.cs` | Empaquetado ABGR (`0xAABBGGRR`), mapeo de `GlassStyle` a `AccentState` y cálculo de alpha de gradiente y ventana. |
| `TaskbarGlass/Services/StartupService.cs` | Gestión de inicio automático en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` bajo el valor `"TaskbarGlass"`. |
| `TaskbarGlass.Tests/TaskbarGlass.Tests.csproj` | Proyecto de pruebas unitarias con **xUnit** (`2.9.2`). |
| `TaskbarGlass.Tests/TaskbarGlassTests.cs` | Pruebas unitarias de `ColorHelper`, `SettingsStore` y `TaskbarGlassService` usando `FakeTaskbarNativeApi`. |

Para detalles técnicos de bajo nivel (P/Invoke, structs Win32, ciclo de vida del timer y manejo de errores), consulta [ARCHITECTURE.md](ARCHITECTURE.md).

---

## 3. Reglas de desarrollo y arquitectura

### Reglas estrictas de código
1. **Desacoplamiento Win32 (`ITaskbarNativeApi`):**
   - Toda llamada P/Invoke a `user32.dll` o lectura del tema del Registro debe vivir en `TaskbarGlass/Native/Win32TaskbarApi.cs` detrás de `ITaskbarNativeApi`.
   - Nunca acoples `TaskbarGlassService` ni los helpers directamente a P/Invoke; esto permite ejecutar pruebas unitarias sin depender de `Shell_TrayWnd` real.
2. **Restauración limpia obligatoria:**
   - Cualquier cambio al flujo de salida, pausa (`Enabled = false`) o manejo de señales debe garantizar que `TaskbarGlassService.Restore()` restablezca tanto `ACCENT_DISABLED` (`gradientColor: 0, accentFlags: 0`) como la opacidad de ventana (`alpha: 255`, removiendo `WS_EX_LAYERED`).
   - El flag CLI `--restore` en `Program.cs` debe ejecutarse **antes** de adquirir el `Mutex` de instancia única para poder restaurar la barra desde scripts o instaladores en cualquier momento.
3. **Regla crítica de Acrylic en Windows (`alpha > 0`):**
   - En `ColorHelper.ComputeGradientColor`, `ACCENT_ENABLE_ACRYLICBLURBEHIND` trata `alpha == 0` como inválido/opaco en Windows. Mantén siempre la guarda que fuerza `alpha = 1` cuando `style == GlassStyle.Acrylic && alpha == 0`.
4. **Orden de canales Win32 (`0xAABBGGRR`):**
   - `AccentPolicy.GradientColor` usa formato **ABGR little-endian**, no ARGB. Usa siempre `ColorHelper.PackAbgr(a, r, g, b)`.
5. **Compatibilidad con el monorepo:**
   - Framework objetivo: `net8.0-windows10.0.22621.0`, plataforma `win-x64`.
   - El ejecutable publicado se espera en `apps/TaskbarGlass/TaskbarGlass.exe` (verificado por `WinToolsLauncher` en `AppDiscoveryService.cs` y empaquetado por `build_release.ps1`).
   - No cambies `AssemblyName` (`TaskbarGlass`) ni el nombre de la solución (`TaskbarGlass.sln`) sin actualizar los 5 puntos indicados en `../AGENTS.md`.
6. **Idioma y estilo:**
   - Identificadores, tipos, métodos y pruebas en **inglés** (`PascalCase` / `camelCase`, `Nullable` habilitado, `ImplicitUsings` habilitado).
   - Textos de interfaz de usuario (menú de bandeja, tooltip) y documentación del proyecto en **español**.

---

## 4. Comandos de verificación

Ejecuta siempre pruebas y compilación antes de dar por terminada una tarea:

```powershell
# Ejecutar pruebas unitarias en Release (como corre el pipeline del monorepo)
dotnet test TaskbarGlass.sln -c Release --nologo

# Compilar solución completa
dotnet build TaskbarGlass.sln -c Release --nologo

# Publicar ejecutable win-x64 (dependiente del runtime .NET 8)
dotnet publish TaskbarGlass\TaskbarGlass.csproj -c Release -r win-x64 --self-contained false -o .\publish --nologo
```

---

## 5. Pruebas y cobertura mínima esperada

Al modificar:
- `ColorHelper` -> verifica empaquetado ABGR, mapeo de `GlassStyle`, alpha mínimo en Acrylic y cálculo de `ComputeWindowAlpha`.
- `SettingsStore` -> verifica serialización/deserialización, clamping de rangos (`OpacityPercent` 0..100, `RefreshIntervalMs` 50..2000) y fallback ante JSON ausente o corrupto.
- `TaskbarGlassService` -> verifica mediante `FakeTaskbarNativeApi` que `Apply` y `Restore` procesen todos los handles devueltos por `FindTaskbarWindows()` y que `Apply` con `Enabled = false` delegue en `Restore()`.

---

## 6. Convenciones de Git y mantenimiento documental

- **No commitear:** `bin/`, `obj/`, `publish/`, `*.user`, `*.suo`, artefactos de compilación, logs (`*.log`) ni configuraciones locales de usuario.
- **Registro de cambios:** Documenta cada cambio relevante en [Logs.md](Logs.md) (y en el `Logs.md` raíz del monorepo si impacta la suite o versión global).
- **Documentación sincronizada:** Si agregas o cambias opciones del menú de bandeja, estilos, porcentajes de transparencia o argumentos CLI, actualiza [README.md](README.md) y [ARCHITECTURE.md](ARCHITECTURE.md).
