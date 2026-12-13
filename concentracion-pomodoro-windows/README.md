# Pomodoro Glass (Windows)

Aplicación nativa para Windows 10/11 construida con **.NET 8**, **WPF** y un **Servicio de Windows** privilegiado, inspirada en [pomodoro-work-time-MacOS](https://github.com/diegoeguz90/pomodoro-work-time-MacOS.git).

Vive en la bandeja del sistema (*System Tray*), combina un temporizador Pomodoro configurable con síntesis de audio PCM en memoria, notificaciones locales y un bloqueador de dominios de doble capa (`hosts` + **Windows Firewall** + terminación de conexiones TCP activas).

---

## Características

### 1. Interfaz "Glass" en bandeja del sistema
- **Icono en bandeja del sistema (`NotifyIcon`):** tooltip en tiempo real con la cuenta regresiva, clic izquierdo para abrir/ocultar el popover y clic derecho para menú rápido (*Iniciar/Pausar*, *Reiniciar*, *Salir*).
- **Popover translúcido (`360×510`):** backdrop Acrylic nativo de Windows 11 (`DwmSetWindowAttribute`), esquinas redondeadas y acentos por fase.
- **Tres pestañas:**
  - **Temporizador:** anillo de progreso circular, cuenta regresiva monoespaciada, selector de fase (*Enfoque*, *Descanso corto*, *Descanso largo*), indicador de ciclos, controles (*Iniciar / Pausar*, *Reiniciar*, *Saltar*) y píldora de estado del bloqueo.
  - **Dominios:** ingreso con normalización automática de URLs (`https://www.youtube.com/watch?v=...` → `youtube.com`), toggle por dominio y eliminación.
  - **Ajustes:** duración configurable (25 / 5 / 15 min y 4 ciclos por defecto), volumen, silencio, *tick-tock* opcional, sonidos de transición, notificaciones de Windows, autorización del servicio con 1 clic y botón para desactivar DoH en Chrome/Edge/Brave.

### 2. Temporizador, Sonidos y Notificaciones
- `PomodoroManager` calcula el tiempo restante contra una marca `DateTimeOffset.UtcNow` y se reconcilia automáticamente al despertar de suspensión (`SystemEvents.PowerModeChanged`).
- `SoundManager` sintetiza acordes y tonos armónicos en memoria (WAV PCM 44.1 kHz, 16-bit) sin archivos externos.

### 3. Bloqueo de Dominios de doble capa (`hosts` + Firewall + TCP Kill)
- **Servicio privilegiado (`PomodoroGlass.Service`):** servicio de Windows (`PomodoroGlassBlocker`) que expone únicamente `Ping`, `ApplyBlock`, `ClearBlock`, `DisableBrowserDoh` y `GetBrowserDohStatus` vía Named Pipe seguro (`\\.\pipe\PomodoroGlassBlockerPipe`).
- **Validación y expansión:** `DomainValidator` rechaza IPs, `localhost`, `.local`, espacios y caracteres peligrosos; `DomainExpander` añade subdominios y dominios asociados (p. ej. `youtu.be`, `m.youtube.com`, rangos CIDR de Meta).
- **Capa 1 (`hosts` + DNS flush):** edición atómica de `C:\Windows\System32\drivers\etc\hosts` delimitada por `# BEGIN POMODORO_GLASS_BLOCKER` / `# END POMODORO_GLASS_BLOCKER` y limpieza de caché DNS (`DnsFlushResolverCache`).
- **Capa 2 (Firewall + cierre de conexiones):** resuelve IPs antes de editar `hosts`, crea reglas salientes de Windows Firewall (`PomodoroGlass_Block_v4` / `v6`) y cierra conexiones TCP activas (`iphlpapi.dll` `SetTcpEntry`) para cortar pestañas ya abiertas.
- **Fail-safe:** el bloqueo solo se activa durante *Enfoque* en curso y se limpia al pausar, entrar en descanso, reiniciar, cerrar la app o iniciar/detener el servicio.

---

## Estructura del proyecto

```text
concentracion-pomodoro-windows/
├── PomodoroGlass.sln
├── Agents.md                              # Reglas e invariantes para agentes de IA
├── Logs.md                                # Registro cronológico de cambios y verificaciones
├── README.md
├── .gitignore
├── Artefactos/
│   └── arquitectura.md                    # Diagrama de componentes, secuencia IPC y persistencia
├── scripts/
│   └── build.ps1                          # Publicación Release en dist/PomodoroGlass/
├── src/
│   ├── PomodoroGlass.Core/                # Modelos, validación/expansión de dominios y protocolo IPC
│   ├── PomodoroGlass.Service/             # Servicio Windows privilegiado (hosts, firewall, DoH)
│   └── PomodoroGlass.App/                 # App WPF Glass en bandeja del sistema + Resources/AppIcon.ico
└── tests/
    └── PomodoroGlass.Tests/               # Pruebas unitarias xUnit (ValidatorAndHostsTests)
```

---

## Requisitos, compilación y pruebas

- **Requisitos:** Windows 10/11 (x64) y **.NET 8 SDK** (para compilar) o **.NET 8 Desktop Runtime** (para ejecutar).

### Ejecutar pruebas unitarias
```powershell
dotnet test
```

### Compilar distribución en `dist\PomodoroGlass`
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
```
Luego ejecuta `dist\PomodoroGlass\PomodoroGlass.exe` y pulsa **Autorizar servicio de bloqueo** en la pestaña **Ajustes** (solicitará elevación UAC una sola vez para registrar e iniciar `PomodoroGlassBlocker`).
