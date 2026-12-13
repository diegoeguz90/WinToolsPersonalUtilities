param(
    [string]$Configuration = "Release",
    [string]$OutputDir = "$PSScriptRoot\..\dist\PomodoroGlass"
)

$ErrorActionPreference = "Stop"

Write-Host "Compilando solución PomodoroGlass ($Configuration)..." -ForegroundColor Cyan

if (Test-Path $OutputDir) {
    Remove-Item $OutputDir -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDir | Out-Null

$root = Resolve-Path "$PSScriptRoot\.."

dotnet publish "$root\src\PomodoroGlass.App\PomodoroGlass.App.csproj" `
    -c $Configuration `
    -r win-x64 `
    --self-contained false `
    -o $OutputDir

dotnet publish "$root\src\PomodoroGlass.Service\PomodoroGlass.Service.csproj" `
    -c $Configuration `
    -r win-x64 `
    --self-contained false `
    -o $OutputDir

Write-Host "Listo. Binarios generados en: $OutputDir" -ForegroundColor Green
Write-Host "Ejecuta PomodoroGlass.exe y autoriza el servicio desde la pestaña Ajustes." -ForegroundColor Yellow
