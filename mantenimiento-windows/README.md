# CleanWin

Aplicación nativa de **Windows 11** construida en **C# / .NET 8** y **WPF** (con backdrop Mica nativo y detección automática de modo claro/oscuro) para diagnóstico, limpieza granular y mantenimiento seguro a nivel de software. Equivalente nativo en Windows 11 de [clean-mac-os](https://github.com/diegoeguz90/clean-mac-os).

## Características principales

- **Identidad nativa Windows 11:** Barra lateral con `Segoe Fluent Icons`, soporte automático de modo claro/oscuro y Mica (`DwmSetWindowAttribute`), ícono personalizado `.ico`, barra de progreso en tiempo real y efectos de sonido del sistema desactivables (`MessageBeep`).
- **Diagnóstico configurable y concurrente:** Escanea en paralelo las rutas:
  - Cachés y Temporales (`%TEMP%`, `INetCache`, `CrashDumps`, `D3DSCache`)
  - Datos de Aplicaciones (`%APPDATA%`, `%LOCALAPPDATA%`)
  - Registros y Volcados (`WER`, `C:\Windows\Temp`, `C:\Windows\Logs`)
  - Descargas (`%USERPROFILE%\Downloads`)
  - Aplicaciones Instaladas (`%LOCALAPPDATA%\Programs`, `C:\Program Files`)
  - Cachés de desarrollo (`pip`, `uv`, `npm`, `NuGet`, `Cargo`, `Gradle`, `Hugging Face`, `Docker`)
  - Caché de Windows Update (`C:\Windows\SoftwareDistribution\Download` y `DeliveryOptimization`)
- **Vista NTFS y Papelera:** Espacio usado, disponible y tamaño purgable de la Papelera de reciclaje (`SHQueryRecycleBin`), más desglose por categoría.
- **Selección granular y Dry Run:** Árbol expandible con checkboxes de 3 estados y cálculo en tiempo real del espacio a liberar. Las categorías sensibles y archivos grandes aparecen **desmarcados por defecto**. Nada se borra sin confirmación explícita (*Dry Run*), enviando a la Papelera de reciclaje por defecto.
- **Desinstalador limpio:** Inspecciona aplicaciones del Registro (`Uninstall` HKLM/HKCU) y `%LOCALAPPDATA%\Programs`, detectando restos en `AppData\Roaming`, `AppData\Local`, `ProgramData`, `Temp` y `Menú Inicio`, con cierre de procesos activos y elevación UAC bajo demanda.
- **CLI Agent-Friendly (`cleanwin`):** Interfaz de línea de comandos con salida `--json` y modo *Dry Run* por defecto (`status`, `scan`, `clean --confirm`, `apps`, `inspect`, `uninstall --confirm`, `health`).
- **Salud del sistema:** Inspector de elementos de inicio (`HKCU\...\Run`, `HKLM\...\Run`, Carpeta Inicio) y acciones rápidas para `winget`, cachés `uv`/`npm`/`NuGet` y `ipconfig /flushdns`.

## Seguridad

- **`PathGuard`** bloquea por defecto el escaneo y borrado en `Documents`, `Desktop`, `Pictures`, `OneDrive`, `.ssh`, `.gnupg`, `Credentials`, `Protect`, y rutas críticas del sistema (`System32`, `SysWOW64`, `WinSxS`, `WindowsApps`, `Recovery`, `$Recycle.Bin`).
- Soporte para lista personalizada de exclusiones y filtro por antigüedad mínima de archivos.

## Requisitos y Compilación

- Windows 11 (x64)
- .NET 8.0 SDK

### Compilar y empaquetar

```powershell
.\scripts\build_app.ps1
```

### Ejecutar pruebas unitarias

```powershell
dotnet test CleanWin.sln -c Release
```

### Uso de la CLI (`cleanwin`)

```powershell
cleanwin status --json
cleanwin scan --category UserCaches --min-age 7 --json
cleanwin clean --category UserCaches --json             # Dry Run (solo vista previa)
cleanwin clean --category UserCaches --confirm --json   # Ejecuta limpieza (Papelera por defecto)
cleanwin apps --json
cleanwin inspect "NombreApp" --json
cleanwin health --json
```
