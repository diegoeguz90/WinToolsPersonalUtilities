# TaskbarGlass

Utilidad ligera y portable para Windows 11 que aplica un efecto de **vidrio esmerilado** (*Acrylic*), desenfoque suave (*Blur*) o cristal transparente (*Clear*) a la barra de tareas nativa (`Shell_TrayWnd` y monitores secundarios), sin instalar software de terceros ni modificar archivos del sistema.

## Características

- **Efecto vidrio esmerilado (Acrylic)** por defecto, usando las APIs nativas de composición de Windows (`SetWindowCompositionAttribute`).
- **Soporte multimonitor** (`Shell_TrayWnd` y `Shell_SecondaryTrayWnd`).
- **Icono en la bandeja del sistema** con menú rápido para cambiar:
  - Estilo: `Acrylic`, `Blur` o `Clear`.
  - Opacidad: `15%`, `35%`, `55%`, `75%`.
  - Tinte: `Automático` (según tema claro/oscuro de Windows), `Oscuro` o `Claro`.
  - Pausar / reanudar (doble clic en el icono o desde el menú).
  - Iniciar con Windows (opcional).
- **Restauración limpia:** al salir, devuelve la barra de tareas a su apariencia original.
- **Modo CLI rápido:** ejecuta `TaskbarGlass.exe --restore` para restaurar la barra inmediatamente.

## Compilación y pruebas

```powershell
dotnet test TaskbarGlass.sln -c Release
dotnet build TaskbarGlass.sln -c Release
```
