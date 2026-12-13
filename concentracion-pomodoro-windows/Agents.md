# Agents.md — Guía para Agentes de IA

Este documento define las reglas, el contexto técnico, los invariantes de seguridad y los flujos de verificación obligatorios para cualquier agente de IA que trabaje sobre **Pomodoro Glass (`concentracion-pomodoro-windows`)**.

---

## 1. Contexto del Proyecto

- **Plataforma:** Windows 10 / Windows 11 (`net8.0-windows`, `win-x64`).
- **Stack:** C# / .NET 8, WPF (`PomodoroGlass.App`), Windows Forms (`NotifyIcon` para bandeja del sistema), Windows Service (`Microsoft.Extensions.Hosting.WindowsServices`), Named Pipes (`System.IO.Pipes`), P/Invoke (`dwmapi.dll`, `dnsapi.dll`, `iphlpapi.dll`), Windows Firewall (`netsh advfirewall`) y xUnit.
- **Arquitectura de cuatro proyectos (`PomodoroGlass.sln`):**
  1. `src/PomodoroGlass.Core/` (`net8.0`) — Modelos (`PomodoroModels.cs`), validación/expansión de dominios (`DomainValidator`, `DomainExpander`) y contrato IPC (`BlockerProtocol.cs`).
  2. `src/PomodoroGlass.Service/` (`net8.0-windows`) — Servicio privilegiado de Windows (`PomodoroGlassBlocker`) ejecutado como `LocalSystem` que expone el Named Pipe `\\.\pipe\PomodoroGlassBlockerPipe`.
  3. `src/PomodoroGlass.App/` (`net8.0-windows`) — Aplicación de escritorio WPF en bandeja del sistema (`PomodoroGlass.exe`), temporizador, síntesis de audio en memoria y cliente IPC.
  4. `tests/PomodoroGlass.Tests/` (`net8.0-windows`) — Pruebas unitarias xUnit.

---

## 2. Reglas de Diseño y Seguridad (Invariantes)

1. **Validación estricta de dominios:**
   - Todo dominio ingresado por el usuario debe normalizarse con `DomainValidator.Normalize(...)` en la UI y revalidarse con `DomainValidator.IsValidDomain(...)` en `PomodoroGlass.Service` antes de modificar `hosts` o reglas de firewall.
   - Nunca permitir espacios, caracteres de control, saltos de línea, metacaracteres de shell, direcciones IP, `localhost` ni `.local`.
2. **Orden estricto del bloqueo de doble capa:**
   - `FirewallBlocker.ApplyBlockAsync(...)` **debe resolver las IPs (IPv4/IPv6) antes** de que `HostsFileEditor.ApplyBlock(...)` escriba `127.0.0.1` / `::1` en `C:\Windows\System32\drivers\etc\hosts`. De lo contrario, la resolución DNS devolvería loopback y el bloqueo de firewall + cierre de conexiones TCP (`SetTcpEntry`) no tendría efecto sobre pestañas ya abiertas.
3. **Edición segura y atómica de `hosts`:**
   - Nunca sobrescribir entradas existentes del usuario. Usar exclusivamente el bloque delimitado por `# BEGIN POMODORO_GLASS_BLOCKER` y `# END POMODORO_GLASS_BLOCKER`.
   - Escribir a archivo temporal en el mismo directorio (`drivers\etc`), reemplazar con `File.Move(..., overwrite: true)` y limpiar caché DNS con `DnsFlushResolverCache` (`dnsapi.dll`).
4. **Bloqueo fail-safe:**
   - El bloqueo solo debe estar activo mientras `IsRunning == true` y `CurrentPhase == PomodoroPhase.Focus`.
   - Limpiar automáticamente al pausar, entrar en descanso, reiniciar, cerrar la aplicación (`App.ExitApplicationAsync`) y al iniciar/detener el servicio (`PipeServerWorker.StartAsync` / `StopAsync`).
5. **Temporizador resistente a suspensión:**
   - `PomodoroManager` calcula el tiempo restante contra `_targetEndTime` (`DateTimeOffset.UtcNow`) y se reconcilia en `SystemEvents.PowerModeChanged` (`PowerModes.Resume`). No depender de contadores incrementales por tick.
6. **Elevación UAC y servicio de Windows:**
   - La GUI (`PomodoroGlass.exe`) **no** debe requerir ejecutarse como administrador.
   - El registro del servicio desde `BlockerClient.InstallOrStartServiceAsync()` usa `powershell.exe -EncodedCommand` (UTF-16LE Base64) con `New-Service` y `Start-Service` bajo `Verb = "runas"`. **No** usar `sc.exe` en línea con comillas anidadas dentro de `-Command`, ya que el parser de PowerShell rompe el argumento `binPath=`.
   - El Named Pipe (`PipeServerWorker.CreateSecurePipeServer`) debe otorgar `PipeAccessRights.ReadWrite` a `AuthenticatedUserSid` para permitir comunicación desde la GUI estándar hacia el servicio `LocalSystem`.
7. **P/Invoke con `LibraryImport`:**
   - Tanto `PomodoroGlass.Service.csproj` como `PomodoroGlass.App.csproj` requieren `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` para el generador de código fuente `[LibraryImport]`.

---

## 3. Comandos de Compilación, Pruebas y Publicación

- **Compilar solución completa:**
  ```powershell
  dotnet build
  ```
- **Ejecutar pruebas unitarias:**
  ```powershell
  dotnet test --verbosity normal
  ```
- **Publicar distribución lista para ejecutar en `dist\PomodoroGlass\`:**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
  ```

---

## 4. Checklist Obligatorio al Hacer Cambios

1. Si modificas `PomodoroGlass.Core` o `PomodoroGlass.Service`, ejecuta `dotnet test` y verifica que todas las pruebas pasen.
2. Si modificas `PomodoroGlass.Service`, recuerda que si el servicio `PomodoroGlassBlocker` ya estaba instalado y en ejecución en la máquina del usuario, debe detenerse/reautorizarse desde **Ajustes → Autorizar servicio de bloqueo** tras recompilar `dist\PomodoroGlass\`.
3. Ejecuta `.\scripts\build.ps1` para mantener actualizados `dist\PomodoroGlass\PomodoroGlass.exe` y `PomodoroGlass.Service.exe` si el cambio afecta binarios distribuibles.
4. Verifica que `dotnet build` termine con `0` errores y `0` advertencias.
5. Actualiza `Logs.md` con la fecha, los cambios realizados y la verificación ejecutada.
