param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"

Write-Host "=== 1. Generando ícono AppIcon.ico ==="
powershell -ExecutionPolicy Bypass -File scripts\generate_icon.ps1

Write-Host "=== 2. Ejecutando pruebas unitarias ==="
dotnet test CleanWin.sln -c Release

Write-Host "=== 3. Publicando CleanWin.App y CleanWin.CLI ==="
if (Test-Path "dist\CleanWin") {
    Remove-Item -Recurse -Force "dist\CleanWin"
}

dotnet publish src\CleanWin.App\CleanWin.App.csproj -c Release -r win-x64 --self-contained:$SelfContained -o dist\CleanWin
dotnet publish src\CleanWin.CLI\CleanWin.CLI.csproj -c Release -r win-x64 --self-contained:$SelfContained -o dist\CleanWin\cli

Write-Host "Compilación completada en dist\CleanWin\ (GUI: CleanWin.exe, CLI: cli\cleanwin.exe)"
