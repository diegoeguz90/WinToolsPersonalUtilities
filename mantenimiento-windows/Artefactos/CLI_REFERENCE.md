# Referencia de CLI (`cleanwin.exe`)

La CLI `CleanWin.CLI` (`cleanwin.exe`) está diseñada para uso humano y automatización por agentes de IA. Soporta salida estructurada en JSON (`--json`, camelCase) y opera en modo **Dry Run** por defecto en comandos destructivos.

---

## Comandos disponibles

| Comando | Descripción | Flags principales |
| --- | --- | --- |
| `status` | Estado de privilegios, volumen NTFS, espacio disponible y Papelera | `--json` |
| `scan` | Escaneo de solo lectura por categorías | `--category <nombre>`, `--min-age <días>`, `--json` |
| `clean` | Limpieza segura (Dry Run por defecto) | `--category <nombre>`, `--min-age <días>`, `--permanent`, `--confirm`, `--json` |
| `apps` | Lista aplicaciones instaladas detectadas | `--json` |
| `inspect "<NombreApp>"` | Inspecciona una app y sus restos en disco | `--json` |
| `uninstall "<NombreApp>"` | Desinstala una app y limpia restos (Dry Run por defecto) | `--permanent`, `--confirm`, `--json` |
| `health` | Inspecciona elementos de inicio del sistema | `--json` |
| `--help`, `-h`, `help` | Muestra la ayuda de uso | — |

---

## Categorías válidas (`--category`)

Definidas en `CleanWin.Core.Models.ScanCategory`:

- `UserCaches` — Cachés y temporales de usuario (`%TEMP%`, `INetCache`, `CrashDumps`, `D3DSCache`)
- `AppData` — Datos de aplicaciones (`%APPDATA%`, `%LOCALAPPDATA%`) *(sensible)*
- `SystemLogs` — Registros y volcados (`WER`, `C:\Windows\Temp`, `CrashDumps`)
- `Downloads` — Descargas (`%USERPROFILE%\Downloads`) *(sensible)*
- `InstalledApps` — Aplicaciones instaladas (`Uninstall` y `%LOCALAPPDATA%\Programs`) *(sensible)*
- `DevCaches` — Cachés de desarrollo (`pip`, `uv`, `npm`, `NuGet`, `Cargo`, `Gradle`, `Hugging Face`, `Docker`)
- `WindowsUpdate` — Caché de Windows Update *(sensible)*

---

## Reglas de seguridad para agentes que invoquen `cleanwin`

1. **Usar `--json` siempre** para parsear resultados de forma determinista.
2. **Ejecutar primero sin `--confirm`** (`clean` / `uninstall`) para revisar el plan de *Dry Run*.
3. **Preferir Papelera por defecto:** evitar `--permanent` salvo indicación explícita del usuario.
4. **Códigos de salida:** `0` indica éxito; `2` indica comando desconocido o error de argumentos.
