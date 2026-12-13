param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"

Write-Host "Building & testing Wallpaper4x ($Configuration)..." -ForegroundColor Cyan
dotnet test Wallpaper4x.sln -c $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Publishing self-contained Windows executable ($Runtime)..." -ForegroundColor Cyan
dotnet publish src/Wallpaper4x.App/Wallpaper4x.App.csproj `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o ./publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Done! Executable available at .\publish\Wallpaper4x.exe" -ForegroundColor Green
