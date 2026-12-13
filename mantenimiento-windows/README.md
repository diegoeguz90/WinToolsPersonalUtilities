# CleanWin

Aplicación nativa de **Windows 11** construida en **C# / .NET 8** y **WPF** (con backdrop Mica nativo y detección automática de modo claro/oscuro) para diagnóstico, limpieza granular y mantenimiento seguro a nivel de software. Equivalente nativo en Windows 11 de [clean-mac-os](https://github.com/diegoeguz90/clean-mac-os) e integrada en la suite **WinToolsPersonalUtilities**.

---

## Características principales

- **Identidad nativa Windows 11:** Barra lateral con `Segoe Fluent Icons`, soporte automático de modo claro/oscuro y Mica (`DwmSetWindowAttribute`), ícono personalizado `.ico`, barra de progreso en tiempo real y efectos de sonido del sistema desactivables (`MessageBeep`).
- **Diagnóstico configurable y concurrente:** Escanea en paralelo las rutas:
  - **Cachés y Temporales (`UserCaches`):** `%TEMP%`, `INetCache`, `CrashDumps`, `D3DSCache`
  - **Datos de Aplicaciones (`AppData`):** `%APPDATA%`, `%LOCALAPPDATA%`
  - **Registros y Volcados (`SystemLogs`):** `WER`, `C:\Windows\Temp`, `CrashDumps`
  - **Descargas (`Downloads`):** `%USERPROFILE%\Downloads`
  - **Aplicaciones Instaladas (`InstalledApps`):** Registro `Uninstall` y `%LOCALAPPDATA%\Programs`
  - **Cachés de desarrollo (`DevCaches`):** `pip`, `uv`, `npm`, `NuGet`, `Cargo`, `Gradle`, `Hugging Face`, `Docker`
  - **Caché de Windows Update (`WindowsUpdate`):** `C:\Windows\SoftwareDistribution\Download` y `DeliveryOptimization`
- **Vista NTFS y Papelera:** Espacio usado, disponible y tamaño purgable de la Papelera de reciclaje (`SHQueryRecycleBin`), más desglose por categoría.
- **Selección granular y Dry Run:** Árbol expandible con checkboxes de 3 estados y cálculo en tiempo real del espacio a liberar. Las categorías sensibles y archivos grandes aparecen **desmarcados por defecto**. Nada se borra sin confirmación explícita (*Dry Run*), enviando a la Papelera de reciclaje por defecto.
- **Desinstalador limpio:** Inspecciona aplicaciones del Registro (`Uninstall` HKLM/HKCU) y `%LOCALAPPDATA%\Programs`, detectando restos en `AppData\Roaming`, `AppData\Local`, `ProgramData`, `Temp` y `Menú Inicio`, con cierre de procesos activos y elevación UAC bajo demanda.
- **CLI Agent-Friendly (`cleanwin`):** Interfaz de línea de comandos con salida `--json` y modo *Dry Run* por defecto (`status`, `scan`, `clean`, `apps`, `inspect`, `uninstall`, `health`).
- **Salud del sistema:** Inspector de elementos de inicio (`HKCU\...\Run`, `HKLM\...\Run`, Carpeta Inicio) y acciones rápidas para `winget`, cachés `uv`/`npm`/`NuGet` y `ipconfig /flushdns`.

---

## Seguridad

- **`PathGuard`** normaliza rutas, resuelve symlinks/junctions y bloquea por defecto el escaneo y borrado en `Documents`, `Desktop`, `Pictures`, `OneDrive`, `.ssh`, `.gnupg`, `Credentials`, `Protect`, raíces de unidad, `%USERPROFILE%` y rutas críticas del sistema (`System32`, `SysWOW64`, `WinSxS`, `Boot`, `servicing`, `WindowsApps`, `Recovery`, `System Volume Information`, `$Recycle.Bin`).
- Soporte para lista personalizada de exclusiones y filtro por antigüedad mínima de archivos.

---

## Estructura del repositorio

```text
mantenimiento-windows/
├── CleanWin.sln                 # Solución principal (.NET 8)
├── Agents.md                    # Reglas y guía operativa para agentes de IA
├── Logs.md                      # Historial de cambios del subproyecto
├── Artefactos/
│   ├── ARCHITECTURE.md          # Diagrama de capas y módulos
│   ├── SECURITY_MODEL.md        # Modelo de seguridad y PathGuard
│   └── CLI_REFERENCE.md         # Contrato detallado de comandos de cleanwin.exe
├── scripts/
│   ├── build_app.ps1            # Generación de ícono, pruebas y publicación local
│   └── generate_icon.ps1        # Generador de AppIcon.ico
├── src/
│   ├── CleanWin.Core/           # Lógica de negocio, modelos, servicios y PathGuard
│   ├── CleanWin.App/            # Interfaz gráfica WPF (CleanWin.exe)
│   └── CleanWin.CLI/            # CLI con soporte --json (cleanwin.exe)
└── tests/
    └── CleanWin.Core.Tests/     # Pruebas unitarias xUnit
```

---

## Requisitos y Compilación

- Windows 11 (x64)
- .NET 8.0 SDK (`net8.0-windows`)

### Compilar y empaquetar localmente

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build_app.ps1
```

Genera `dist/CleanWin/CleanWin.exe` y `dist/CleanWin/cli/cleanwin.exe`. (En el empaquetado global de la suite, `../build_release.ps1` publica ambos binarios en `dist/WinToolsSuite/apps/CleanWin/`).

### Ejecutar pruebas unitarias

```powershell
dotnet test CleanWin.sln -c Release --nologo
```

---

## Uso de la CLI (`cleanwin`)

```powershell
cleanwin status --json
cleanwin scan --category UserCaches --min-age 7 --json
cleanwin clean --category UserCaches --json             # Dry Run (solo vista previa)
cleanwin clean --category UserCaches --confirm --json   # Ejecuta limpieza (Papelera por defecto)
cleanwin apps --json
cleanwin inspect "NombreApp" --json
cleanwin uninstall "NombreApp" --confirm --json
cleanwin health --json
```

Para detalles de argumentos, categorías y códigos de salida, consulta [Artefactos/CLI_REFERENCE.md](Artefactos/CLI_REFERENCE.md).

---

## Documentación para desarrollo y agentes de IA

- [Agents.md](Agents.md) — Reglas del repositorio, invariantes de arquitectura/seguridad y flujo de verificación.
- [Logs.md](Logs.md) — Registro cronológico de cambios.
- [Artefactos/ARCHITECTURE.md](Artefactos/ARCHITECTURE.md) — Diagrama de capas y descripción de módulos.
- [Artefactos/SECURITY_MODEL.md](Artefactos/SECURITY_MODEL.md) — Reglas de `PathGuard`, *Dry Run* y elevación UAC.
- [Artefactos/CLI_REFERENCE.md](Artefactos/CLI_REFERENCE.md) — Referencia de la CLI `cleanwin`.
