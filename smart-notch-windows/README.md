# SmartNotch para Windows 11

Réplica nativa para **Windows 11** (C# / .NET 8 / WPF + APIs WinRT & Win32) inspirada en `smart-notch-MacOS`, que convierte el borde superior central de tu pantalla en una **Isla Dinámica** interactiva.

## Características

- **Ventana flotante sin robar foco (`NotchWindow`)**: Ventana transparente `Topmost` con `WS_EX_NOACTIVATE` y `WS_EX_TOOLWINDOW`, visible por encima de las aplicaciones sin aparecer en `Alt+Tab`.
- **Estética Seamless Black + Dark Glass**: Píldora `#000000` colapsada con mini-indicadores laterales y transición fluida hacia panel oscuro al pasar el ratón o fijar (`Ctrl + Shift + I`).
- **Módulos incluidos**:
  1. **Música**: Control universal mediante **SMTC** (`GlobalSystemMediaTransportControlsSessionManager`), compatible con Spotify, Chrome, Edge, Apple Music, VLC, etc.
  2. **Bandeja rápida (`Drag & Drop`)**: Arrastra archivos o carpetas a la isla para guardarlos temporalmente y vuelve a arrastrarlos hacia cualquier aplicación.
  3. **Portapapeles**: Historial automático de texto e imágenes (`Windows.ApplicationModel.DataTransfer.Clipboard`).
  4. **Timer rápido**: Presets (5, 15, 25, 45 min), indicador en el ala derecha y alerta al finalizar.
  5. **Monitor del sistema**: CPU (con sparkline), RAM y espacio en SSD con alertas configurables por umbral.
- **System Tray y Preferencias**: Icono en la bandeja del sistema, soporte multi-monitor, retardo de hover configurable e inicio automático con Windows.

> **Nota:** El módulo de **Agenda** queda reservado para una iteración futura.

## Requisitos y Compilación

- Windows 11 (o Windows 10 19041+)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
# Compilar
dotnet build SmartNotch.sln -c Release

# Ejecutar pruebas
dotnet test SmartNotch.sln

# Ejecutar la aplicación
dotnet run --project SmartNotch\SmartNotch.csproj
```
