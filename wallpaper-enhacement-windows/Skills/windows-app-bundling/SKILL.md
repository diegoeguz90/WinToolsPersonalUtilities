---
name: windows-app-bundling
description: Building and publishing a self-contained Windows WPF + CLI executable with .NET 8.
---

# Windows App Bundling

- Run `Scripts/build_app.ps1` to execute `dotnet test` and `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true`.
- When `--cli` or `--help` is passed to `Wallpaper4x.exe`, `App.OnStartup` calls `AttachConsole(-1)` and runs `CLIRunner.RunAsync` before shutting down.
