param(
    [string]$Version = "1.3.0",
    [switch]$SelfContained,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$RepoRoot = $PSScriptRoot
$SuiteDir = Join-Path $RepoRoot "dist\WinToolsSuite"
$SelfContainedFlag = if ($SelfContained) { "true" } else { "false" }

Write-Host "=== WinToolsPersonalUtilities Build & Installer (v$Version) ===" -ForegroundColor Cyan

if (-not $SkipTests) {
    Write-Host "`n[1/5] Ejecutando pruebas unitarias..." -ForegroundColor Yellow
    dotnet test (Join-Path $RepoRoot "mantenimiento-windows\CleanWin.sln") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "Fallaron las pruebas de CleanWin." }

    dotnet test (Join-Path $RepoRoot "smart-notch-windows\SmartNotch.sln") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "Fallaron las pruebas de SmartNotch." }

    dotnet test (Join-Path $RepoRoot "wallpaper-enhacement-windows\Wallpaper4x.sln") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "Fallaron las pruebas de Wallpaper4x." }

    dotnet test (Join-Path $RepoRoot "concentracion-pomodoro-windows\PomodoroGlass.sln") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "Fallaron las pruebas de PomodoroGlass." }

    dotnet test (Join-Path $RepoRoot "taskbar-glass-windows\TaskbarGlass.sln") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "Fallaron las pruebas de TaskbarGlass." }
}

Write-Host "`n[2/5] Limpiando carpeta de salida..." -ForegroundColor Yellow
if (Test-Path $SuiteDir) {
    Remove-Item -Recurse -Force $SuiteDir
}
New-Item -ItemType Directory -Path $SuiteDir -Force | Out-Null

Write-Host "`n[3/5] Publicando WinToolsLauncher..." -ForegroundColor Yellow
dotnet publish (Join-Path $RepoRoot "launcher\WinToolsLauncher\WinToolsLauncher.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o $SuiteDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando WinToolsLauncher." }

Write-Host "`n[4/5] Publicando aplicaciones de la suite..." -ForegroundColor Yellow
dotnet publish (Join-Path $RepoRoot "mantenimiento-windows\src\CleanWin.App\CleanWin.App.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\CleanWin") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando CleanWin." }

dotnet publish (Join-Path $RepoRoot "mantenimiento-windows\src\CleanWin.CLI\CleanWin.CLI.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\CleanWin\cli") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando CleanWin.CLI." }

dotnet publish (Join-Path $RepoRoot "smart-notch-windows\SmartNotch\SmartNotch.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\SmartNotch") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando SmartNotch." }

dotnet publish (Join-Path $RepoRoot "wallpaper-enhacement-windows\src\Wallpaper4x.App\Wallpaper4x.App.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\Wallpaper4x") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando Wallpaper4x." }

dotnet publish (Join-Path $RepoRoot "reunion-notes-windows\ReunionNotesWin.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\ReunionNotesWin") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando ReunionNotesWin." }

dotnet publish (Join-Path $RepoRoot "concentracion-pomodoro-windows\src\PomodoroGlass.App\PomodoroGlass.App.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\PomodoroGlass") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando PomodoroGlass.App." }

dotnet publish (Join-Path $RepoRoot "concentracion-pomodoro-windows\src\PomodoroGlass.Service\PomodoroGlass.Service.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\PomodoroGlass") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando PomodoroGlass.Service." }

dotnet publish (Join-Path $RepoRoot "taskbar-glass-windows\TaskbarGlass\TaskbarGlass.csproj") `
    -c Release -r win-x64 --self-contained $SelfContainedFlag `
    -p:Version=$Version -o (Join-Path $SuiteDir "apps\TaskbarGlass") --nologo
if ($LASTEXITCODE -ne 0) { throw "Error compilando TaskbarGlass." }

Write-Host "`nLimpiando runtimes no-Windows/no-x64..." -ForegroundColor Yellow
$RuntimesToRemove = @("linux-*", "osx-*", "android-*", "ios-*", "maccatalyst-*", "tvos-*", "browser*", "win-arm64", "win-x86")
Get-ChildItem -Path $SuiteDir -Directory -Recurse -Filter "runtimes" | ForEach-Object {
    Get-ChildItem -Path $_.FullName -Directory -Recurse | Where-Object {
        $dirName = $_.Name
        $RuntimesToRemove | Where-Object { $dirName -like $_ }
    } | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object {
        if (Test-Path $_.FullName) {
            Remove-Item -Path $_.FullName -Recurse -Force
        }
    }
}

Write-Host "`n[5/5] Generando instalador con Inno Setup..." -ForegroundColor Yellow
$IsccCandidates = @(
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe",
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
)
$IsccPath = $IsccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $IsccPath) {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { $IsccPath = $cmd.Source }
}
if (-not $IsccPath) {
    throw "No se encontró ISCC.exe (Inno Setup 6)."
}

& $IsccPath "/DAppVersion=$Version" (Join-Path $RepoRoot "installer\WinToolsSuite.iss")
if ($LASTEXITCODE -ne 0) { throw "Error generando el instalador con Inno Setup." }

$InstallerPath = Join-Path $RepoRoot "dist\WinToolsPersonalUtilities-Setup-v$Version.exe"
Write-Host "`nListo! Instalador generado en: $InstallerPath" -ForegroundColor Green
