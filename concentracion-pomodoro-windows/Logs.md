# Logs.md — Registro de Agentes

Registro cronológico de tareas, decisiones técnicas, incidencias resueltas y verificaciones ejecutadas durante el desarrollo de **Pomodoro Glass (Windows)**.

---

## Sesión 2026-12-13

### 1. Implementación inicial nativa para Windows (.NET 8 + WPF + Windows Service)
- **Acciones:**
  - Creación de la solución [PomodoroGlass.sln](PomodoroGlass.sln) con cuatro proyectos:
    - [PomodoroGlass.Core](src/PomodoroGlass.Core/PomodoroGlass.Core.csproj): [PomodoroModels.cs](src/PomodoroGlass.Core/Models/PomodoroModels.cs), [DomainValidator.cs](src/PomodoroGlass.Core/Validation/DomainValidator.cs), [DomainExpander.cs](src/PomodoroGlass.Core/Validation/DomainExpander.cs) y [BlockerProtocol.cs](src/PomodoroGlass.Core/IPC/BlockerProtocol.cs).
    - [PomodoroGlass.Service](src/PomodoroGlass.Service/PomodoroGlass.Service.csproj): [Program.cs](src/PomodoroGlass.Service/Program.cs), [PipeServerWorker.cs](src/PomodoroGlass.Service/PipeServerWorker.cs), [HostsFileEditor.cs](src/PomodoroGlass.Service/HostsFileEditor.cs), [FirewallBlocker.cs](src/PomodoroGlass.Service/FirewallBlocker.cs) y [BrowserDohManager.cs](src/PomodoroGlass.Service/BrowserDohManager.cs).
    - [PomodoroGlass.App](src/PomodoroGlass.App/PomodoroGlass.App.csproj): [App.xaml.cs](src/PomodoroGlass.App/App.xaml.cs), [MainWindow.xaml](src/PomodoroGlass.App/MainWindow.xaml), [MainWindow.xaml.cs](src/PomodoroGlass.App/MainWindow.xaml.cs), [NativeGlassHelper.cs](src/PomodoroGlass.App/Helpers/NativeGlassHelper.cs), [PomodoroManager.cs](src/PomodoroGlass.App/Managers/PomodoroManager.cs), [SoundManager.cs](src/PomodoroGlass.App/Managers/SoundManager.cs), [NotificationManager.cs](src/PomodoroGlass.App/Managers/NotificationManager.cs) y [BlockerClient.cs](src/PomodoroGlass.App/Managers/BlockerClient.cs).
    - [PomodoroGlass.Tests](tests/PomodoroGlass.Tests/PomodoroGlass.Tests.csproj): [ValidatorAndHostsTests.cs](tests/PomodoroGlass.Tests/ValidatorAndHostsTests.cs).
  - Creación del script de publicación [scripts/build.ps1](scripts/build.ps1) y documentación inicial en [README.md](README.md).
- **Incidencias resueltas:**
  - Agregado `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` en `PomodoroGlass.Service.csproj` y `PomodoroGlass.App.csproj` requerido por `[LibraryImport]` (`SYSLIB1062`).
  - Desambiguación de `System.Windows.Media.Brush` vs `System.Drawing.Brush` en `MainWindow.xaml.cs` y `System.TimeoutException` vs `System.ServiceProcess.TimeoutException` en `BlockerClient.cs`.
  - Alineación de `PomodoroGlass.Tests.csproj` a `net8.0-windows` para referenciar `PomodoroGlass.Service`.
- **Verificación:** `dotnet build` (`0` advertencias, `0` errores), `dotnet test` (`15/15` aprobadas) y `scripts/build.ps1` (`dist\PomodoroGlass\PomodoroGlass.exe` y `PomodoroGlass.Service.exe` generados).

### 2. Generación e incrustación de icono nativo (`AppIcon.ico`)
- **Acciones:**
  - Generación de [src/PomodoroGlass.App/Resources/AppIcon.ico](src/PomodoroGlass.App/Resources/AppIcon.ico) multi-resolución (`16×16`, `32×32`, `48×48`, `64×64`, `128×128`, `256×256`) con estilo Glass.
  - Configuración de `<ApplicationIcon>` y `<Resource>` en [PomodoroGlass.App.csproj](src/PomodoroGlass.App/PomodoroGlass.App.csproj) y extracción del icono asociado en [App.xaml.cs](src/PomodoroGlass.App/App.xaml.cs) para la bandeja del sistema.
- **Verificación:** `dotnet test` (`15/15` aprobadas) y republicación en `dist\PomodoroGlass\`.

### 3. Corrección de autorización UAC del servicio de bloqueo
- **Diagnóstico:** El comando en línea `sc.exe create ... binPath= "\"...\""` pasado vía `powershell.exe -Command` sufría corrupción de comillas al escapar, haciendo fallar el registro del servicio tras aceptar el prompt UAC.
- **Acciones:**
  - Actualización de `InstallOrStartServiceAsync()` en [BlockerClient.cs](src/PomodoroGlass.App/Managers/BlockerClient.cs) para usar `-EncodedCommand` (UTF-16LE Base64) con los cmdlets nativos `Get-Service`, `Stop-Service`, `New-Service` y `Start-Service`, espera activa de estado `Running` y registro de error en archivo temporal para diagnóstico.
- **Verificación:** `dotnet test` (`15/15` aprobadas) y republicación con `scripts/build.ps1`.

### 4. Documentación para agentes de IA y control de versiones
- **Acciones:**
  - Creación de [Agents.md](Agents.md), [.gitignore](.gitignore), [Artefactos/arquitectura.md](Artefactos/arquitectura.md) y actualización de [README.md](README.md) y [Logs.md](Logs.md).
