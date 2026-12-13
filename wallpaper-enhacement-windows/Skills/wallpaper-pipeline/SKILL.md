---
name: wallpaper-pipeline
description: Windows monitor detection, aspect fitting, WIC export, and desktop wallpaper application.
---

# Windows Wallpaper Pipeline

- Detect physical pixel resolutions of all connected monitors via `Screen.AllScreens` + `EnumDisplaySettings(..., ENUM_CURRENT_SETTINGS, ...)`.
- Apply wallpaper via `HKCU\Control Panel\Desktop` (`WallpaperStyle=10`, `TileWallpaper=0`) and `SystemParametersInfo(SPI_SETDESKWALLPAPER, ...)`.
