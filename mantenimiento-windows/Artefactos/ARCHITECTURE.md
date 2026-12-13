# Arquitectura de CleanWin

## Diagrama de Capas

```mermaid
flowchart TD
    UI["CleanWin.App (WPF Windows 11 + Mica)"] --> VM["MainViewModel (INotifyPropertyChanged)"]
    CLI["CleanWin.CLI (cleanwin --json)"] --> Core
    VM --> Core["CleanWin.Core (.NET 8)"]
    Core --> Disk["DiskSpaceService (NTFS + SHQueryRecycleBin)"]
    Core --> Scan["ScannerService (Task.WhenAll)"]
    Core --> Clean["CleanerService (Dry Run + Papelera)"]
    Core --> Uninst["UninstallerService (Registro + UAC)"]
    Core --> Health["HealthService (Inicio + winget/uv/npm/DNS)"]
    Core --> Sound["SoundService (user32 MessageBeep)"]

    Scan --> Guard["PathGuard (Seguridad y Exclusiones)"]
    Clean --> Guard
    Uninst --> Guard
```

## Módulos

- **`CleanWin.Core`**: Biblioteca .NET 8 independiente de la UI con modelos (`ScanCategory`, `FileNode`, `ScanConfig`, `DiskSpaceInfo`, `InstalledAppInfo`, `StartupItem`), seguridad (`PathGuard`) y servicios.
- **`CleanWin.App`**: Aplicación nativa de Windows 11 en WPF con barra lateral, soporte automático claro/oscuro y backdrop Mica (`dwmapi.dll`), barra de progreso en tiempo real, árbol expandible con checkboxes de 3 estados y modal *Dry Run*.
- **`CleanWin.CLI`**: Interfaz de línea de comandos (`cleanwin`) con salida `--json` y modo *Dry Run* por defecto.
- **`CleanWin.Core.Tests`**: Suite de pruebas unitarias con xUnit sobre directorios temporales aislados.
