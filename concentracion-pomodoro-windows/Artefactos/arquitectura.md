# Arquitectura Técnica — Pomodoro Glass (Windows)

## 1. Diagrama de Componentes e IPC

```text
+-----------------------------------+        Named Pipe (JSON/UTF-8)        +-------------------------------------+
| PomodoroGlass.App (Usuario)       |  ===================================> | PomodoroGlass.Service (LocalSystem) |
| - Tray Icon (NotifyIcon)          |   \\.\pipe\PomodoroGlassBlockerPipe   | - PipeServerWorker                  |
| - MainWindow (WPF Acrylic Glass)  |  <=================================== | - FirewallBlocker (netsh + iphlpapi)|
| - PomodoroManager (Timer UTC)     |                                       | - HostsFileEditor (etc\hosts + DNS) |
| - SoundManager (PCM WAV memoria)  |                                       | - BrowserDohManager (HKLM Policies) |
+-----------------------------------+                                       +-------------------------------------+
                 |                                                                             |
                 +----------------------------- referencia compartida -------------------------+
                                               |
                                               v
                                 +---------------------------+
                                 | PomodoroGlass.Core        |
                                 | - PomodoroModels          |
                                 | - DomainValidator         |
                                 | - DomainExpander          |
                                 | - BlockerProtocol         |
                                 +---------------------------+
```

## 2. Secuencia de Bloqueo (`ApplyBlock`)

1. El usuario inicia o reanuda la fase **Enfoque** (`PomodoroManager.StartAsync`).
2. `PomodoroManager` recopila los dominios habilitados y llama a `BlockerClient.ApplyBlockAsync`.
3. `PipeServerWorker` adquiere `_operationLock` y ejecuta en orden estricto:
   - `FirewallBlocker.ApplyBlockAsync`:
     1. Expande dominios con `DomainExpander.ExpandedHosts` y CIDRs conocidos (`DomainExpander.KnownCidrs`).
     2. Resuelve IPs reales (IPv4/IPv6) **antes** de modificar `hosts`.
     3. Crea reglas salientes de bloqueo en Windows Firewall (`PomodoroGlass_Block_v4`, `PomodoroGlass_Block_v6`).
     4. Cierra conexiones TCP IPv4 activas hacia esas IPs (`GetExtendedTcpTable` + `SetTcpEntry` con `MIB_TCP_STATE_DELETE_TCB`).
   - `HostsFileEditor.ApplyBlock`:
     1. Valida cada dominio con `DomainValidator.IsValidDomain`.
     2. Reemplaza el bloque `# BEGIN POMODORO_GLASS_BLOCKER` ... `# END POMODORO_GLASS_BLOCKER` de forma atómica (`File.Move` con `overwrite: true`).
     3. Limpia caché DNS mediante `DnsFlushResolverCache()` (`dnsapi.dll`).

## 3. Persistencia de Estado

- Ubicación de estado de usuario: `%LocalAppData%\PomodoroGlass\state.json` (configuración del temporizador, audio y lista de dominios).
- Registro de políticas DoH (cuando el usuario pulsa *Desactivar DoH en navegadores*):
  - `HKLM\SOFTWARE\Policies\Google\Chrome`
  - `HKLM\SOFTWARE\Policies\Microsoft\Edge`
  - `HKLM\SOFTWARE\Policies\BraveSoftware\Brave`
  - Valores: `DnsOverHttpsMode = "off"`, `BuiltInDnsClientEnabled = 0`.
