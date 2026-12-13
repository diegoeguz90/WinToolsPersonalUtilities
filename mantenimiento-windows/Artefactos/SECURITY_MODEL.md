# Modelo de Seguridad de CleanWin

## 1. Protección de Rutas (`PathGuard`)

Todas las rutas pasan por normalización (`Environment.ExpandEnvironmentVariables` + `Path.GetFullPath` + resolución de symlinks/junctions) con comparación insensible a mayúsculas (`OrdinalIgnoreCase`):

- **Rutas protegidas del sistema:**
  - `C:\Windows\System32`, `C:\Windows\SysWOW64`, `C:\Windows\WinSxS`, `C:\Windows\Boot`, `C:\Windows\servicing`
  - `C:\Program Files\WindowsApps`, `C:\Recovery`, `C:\System Volume Information`
  - `$Recycle.Bin`
- **Rutas protegidas del usuario (por defecto):**
  - `%USERPROFILE%\Documents`
  - `%USERPROFILE%\Desktop`
  - `%USERPROFILE%\Pictures`
  - `%USERPROFILE%\OneDrive`
  - `%USERPROFILE%\.ssh`
  - `%USERPROFILE%\.gnupg`
  - `%USERPROFILE%\AppData\Local\Microsoft\Credentials`
  - `%USERPROFILE%\AppData\Roaming\Microsoft\Protect`
- **Protección adicional:** `PathGuard.CanDelete` rechaza explícitamente las raíces de unidad (`C:\`, `D:\`) y el directorio raíz del usuario (`%USERPROFILE%`).

## 2. Prevención de Borrados Accidentales

- El escáner es de **solo lectura**.
- Categorías sensibles (`Downloads`, `InstalledApps`, `AppData`, `WindowsUpdate`) y archivos grandes (≥ umbral configurado, 500 MB por defecto) aparecen **desmarcados por defecto**.
- Toda limpieza exige confirmación en el modal **Dry Run** (o `--confirm` en la CLI) y envía a la **Papelera de reciclaje** por defecto mediante `Microsoft.VisualBasic.FileIO.FileSystem`.

## 3. Elevación de Privilegios (UAC)

- Cuando una desinstalación o limpieza requiere permisos de administrador (p. ej. `C:\Program Files`), CleanWin solicita elevación nativa de Windows (UAC `Verb = "runas"`) bajo demanda en lugar de almacenar credenciales.
