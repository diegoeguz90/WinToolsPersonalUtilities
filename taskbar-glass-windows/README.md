# TaskbarGlass

Utilidad ligera y portable para **Windows 11 (x64)** que aplica un efecto de **vidrio esmerilado** (*Acrylic*), **desenfoque suave** (*Blur*) o **cristal transparente** (*Clear*) a la barra de tareas nativa (`Shell_TrayWnd` y monitores secundarios `Shell_SecondaryTrayWnd`), sin modificar archivos del sistema.

Forma parte de la suite [WinToolsPersonalUtilities](../README.md).

---

## Características

- **Estilos de composición nativos:**
  - `Acrylic` — Vidrio esmerilado (`ACCENT_ENABLE_ACRYLICBLURBEHIND`, por defecto).
  - `Blur` — Desenfoque suave (`ACCENT_ENABLE_BLURBEHIND`).
  - `Clear` — Cristal transparente (`ACCENT_ENABLE_TRANSPARENTGRADIENT`).
- **Soporte multimonitor:** detecta automáticamente la barra principal (`Shell_TrayWnd`) y las secundarias (`Shell_SecondaryTrayWnd`).
- **Bandeja del sistema (*System Tray*):**
  - **Efecto activo:** activar/pausar (también con doble clic sobre el icono).
  - **Transparencia:** `0%` (solo desenfoque), `10%` (muy sutil) y `20%` (equilibrado, por defecto).
  - **Tinte:** `Automático` (detecta `SystemUsesLightTheme` en Windows), `Oscuro` o `Claro`.
  - **Ventanas (DWM Backdrop):** aplica el `Color de la barra de tareas` (armonizado con la franja inferior del fondo de escritorio), `Mica` o `Mica Alt` a ventanas compatibles.
  - **Iconos del escritorio:** ajusta la opacidad de los iconos del escritorio (`100%`, `75%`, `50%`).
  - **Iniciar con Windows:** registra o elimina la entrada en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- **Reaplicación automática:** mantiene el efecto activo ante cambios de pantalla, tema o refrescos del shell de Windows (`150 ms` por defecto).
- **Restauración limpia:** al salir devuelve la barra de tareas a su estado original (`ACCENT_DISABLED` y opacidad `255`).
- **Modo CLI `--restore`:** ejecuta `TaskbarGlass.exe --restore` para restaurar la barra inmediatamente sin abrir la aplicación en bandeja.

---

## Requisitos

- **Sistema operativo:** Windows 11 (x64), SDK objetivo `net8.0-windows10.0.22621.0`.
- **Runtime / SDK:** [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (para ejecución) y .NET 8 SDK (para compilar y ejecutar pruebas).

---

## Configuración persistente

Las preferencias se guardan automáticamente en formato JSON en:

```text
%APPDATA%\TaskbarGlass\settings.json
```

Valores por defecto: `Style = "Acrylic"`, `OpacityPercent = 35`, `Tint = "Auto"`, `Enabled = true`, `RefreshIntervalMs = 150`.

---

## Compilación y pruebas

```powershell
# Ejecutar pruebas unitarias (xUnit)
dotnet test TaskbarGlass.sln -c Release --nologo

# Compilar solución
dotnet build TaskbarGlass.sln -c Release --nologo

# Publicar ejecutable win-x64
dotnet publish TaskbarGlass\TaskbarGlass.csproj -c Release -r win-x64 --self-contained false -o .\publish --nologo
```

---

## Documentación para desarrolladores y agentes de IA

- [Agents.md](Agents.md) — Reglas del repositorio, convenciones de código, comandos de verificación y relación con el monorepo.
- [ARCHITECTURE.md](ARCHITECTURE.md) — Detalles internos de Win32 (`SetWindowCompositionAttribute`, `WS_EX_LAYERED`, ABGR), ciclo de vida del timer y estrategia de pruebas.
- [Logs.md](Logs.md) — Historial cronológico de cambios del proyecto.
