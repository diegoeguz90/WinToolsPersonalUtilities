# SmartNotch para Windows 11

Réplica nativa para **Windows 11** (**C# / .NET 8 / WPF + WinForms + APIs WinRT & Win32**) que convierte el borde superior central de la pantalla en una **Isla Dinámica** interactiva, integrada en el monorepo [`WinToolsPersonalUtilities`](../README.md).

## Características y Módulos

- **Ventana flotante sin robar foco (`NotchWindow`)**: Ventana transparente `Topmost` con estilos Win32 `WS_EX_NOACTIVATE` y `WS_EX_TOOLWINDOW`, visible por encima de las aplicaciones sin aparecer en `Alt+Tab`.
- **Estética Seamless Black + Dark Glass**: Píldora `#000000` colapsada con mini-indicadores laterales (*wings*) y transición fluida hacia panel oscuro al pasar el ratón o fijar (`Ctrl + Shift + I`).
- **Módulos incluidos (`NotchModuleID`)**:
  1. **Música (`Music`)**: Control universal mediante **SMTC** (`GlobalSystemMediaTransportControlsSessionManager`), compatible con Spotify, Chrome, Edge, Apple Music, VLC, etc.
  2. **Bandeja rápida (`Shelf`)**: Arrastra archivos, carpetas o contenido web a la isla para guardarlos temporalmente y vuelve a arrastrarlos hacia cualquier aplicación.
  3. **Portapapeles (`Clipboard`)**: Historial automático de texto e imágenes (`Windows.ApplicationModel.DataTransfer.Clipboard`) con deduplicación.
  4. **Timer (`Timer`)**: Presets rápidos (5, 15, 25, 45 min), indicador en el ala derecha y alerta al finalizar.
  5. **Monitor del sistema (`System`)**: CPU (con sparkline), RAM y espacio en SSD con alertas configurables por umbral.
- **System Tray y Preferencias**: Icono en la bandeja del sistema, soporte multi-monitor (`PrimaryScreen` / `AllScreens`) con escalado DPI por monitor, retardo de hover configurable (`0.05s` – `0.60s`) e inicio automático con Windows.

> **Nota:** El módulo de **Agenda** queda reservado para una iteración futura.

## Requisitos y Compilación

- **Sistema operativo:** Windows 11 (o Windows 10 19041+)
- **SDK:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`net8.0-windows10.0.22621.0`)

```powershell
# Compilar en Release
dotnet build SmartNotch.sln -c Release

# Ejecutar pruebas unitarias
dotnet test SmartNotch.sln -c Release --nologo

# Ejecutar la aplicación en desarrollo
dotnet run --project SmartNotch\SmartNotch.csproj
```

## Uso y Atajos

| Acción | Comportamiento |
| --- | --- |
| **Hover sobre la píldora** | Expande la isla tras el retardo configurado (`HoverDelay`) |
| **`Ctrl + Shift + I`** | Fija o desfija (`Pin`) la isla abierta globalmente |
| **Doble clic en el icono de bandeja** | Fija o desfija la isla |
| **Clic derecho en el icono de bandeja** | Abre el menú contextual (*Fijar / Desfijar*, *Preferencias...*, *Salir*) |

## Persistencia Local

- **Preferencias:** `%LOCALAPPDATA%\SmartNotch\settings.json`
- **Archivos de la bandeja (`Shelf`):** `%LOCALAPPDATA%\SmartNotch\Shelf\`
- **Inicio automático:** `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (valor `SmartNotch`)

## Estructura del Proyecto

```text
smart-notch-windows/
├── SmartNotch.sln               # Solución principal (.NET 8)
├── SmartNotch/
│   ├── App.xaml(.cs)            # Ciclo de vida, Mutex, TrayIcon y Hotkey global
│   ├── Core/                    # ViewModel, geometría/DPI, controlador multi-monitor y Win32 P/Invoke
│   ├── Managers/                # Lógica de módulos (SMTC, Shelf, Clipboard, Timer, System, Notificaciones)
│   ├── Views/                   # NotchWindow, SettingsWindow y vistas XAML por módulo
│   └── Resources/               # AppIcon.ico
└── SmartNotch.Tests/            # Pruebas unitarias (xUnit)
```

## Documentación para Desarrollo y Agentes

- [Agents.md](Agents.md): Arquitectura interna, invariantes, reglas del repositorio y guías para agentes de IA.
- [Logs.md](Logs.md): Registro cronológico de cambios del proyecto.
