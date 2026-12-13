using System.Diagnostics;
using System.IO;
using WinToolsLauncher.Models;

namespace WinToolsLauncher.Services;

public static class AppDiscoveryService
{
    public static IReadOnlyList<ToolApp> CreateCatalog() =>
    [
        new ToolApp
        {
            Id = "cleanwin",
            Name = "CleanWin",
            Description = "Mantenimiento, limpieza segura, análisis de disco y salud del sistema.",
            ExeRelativePath = Path.Combine("apps", "CleanWin", "CleanWin.exe"),
            ProcessName = "CleanWin",
            AccentHex = "#38BDF8",
            IconGlyph = "\uE74D",
            DevSearchSubPaths =
            [
                Path.Combine("mantenimiento-windows", "dist", "CleanWin", "CleanWin.exe"),
                Path.Combine("mantenimiento-windows", "src", "CleanWin.App", "bin", "Release", "net8.0-windows", "win-x64", "CleanWin.exe"),
                Path.Combine("mantenimiento-windows", "src", "CleanWin.App", "bin", "Release", "net8.0-windows", "CleanWin.exe")
            ]
        },
        new ToolApp
        {
            Id = "smartnotch",
            Name = "SmartNotch",
            Description = "Dynamic Island / Notch inteligente nativo para Windows 11.",
            ExeRelativePath = Path.Combine("apps", "SmartNotch", "SmartNotch.exe"),
            ProcessName = "SmartNotch",
            AccentHex = "#A78BFA",
            IconGlyph = "\uE7F4",
            DevSearchSubPaths =
            [
                Path.Combine("smart-notch-windows", "publish", "SmartNotch.exe"),
                Path.Combine("smart-notch-windows", "SmartNotch", "bin", "Release", "net8.0-windows10.0.22621.0", "win-x64", "SmartNotch.exe"),
                Path.Combine("smart-notch-windows", "SmartNotch", "bin", "Release", "net8.0-windows10.0.22621.0", "SmartNotch.exe")
            ]
        },
        new ToolApp
        {
            Id = "wallpaper4x",
            Name = "Wallpaper4x",
            Description = "Escalado IA con DirectML y procesamiento avanzado de fondos de pantalla.",
            ExeRelativePath = Path.Combine("apps", "Wallpaper4x", "Wallpaper4x.exe"),
            ProcessName = "Wallpaper4x",
            AccentHex = "#34D399",
            IconGlyph = "\uEB9F",
            DevSearchSubPaths =
            [
                Path.Combine("wallpaper-enhacement-windows", "publish", "Wallpaper4x.exe"),
                Path.Combine("wallpaper-enhacement-windows", "src", "Wallpaper4x.App", "bin", "Release", "net8.0-windows", "win-x64", "Wallpaper4x.exe"),
                Path.Combine("wallpaper-enhacement-windows", "src", "Wallpaper4x.App", "bin", "x64", "Release", "net8.0-windows", "Wallpaper4x.exe")
            ]
        },
        new ToolApp
        {
            Id = "reunionnotes",
            Name = "ReunionNotesWin",
            Description = "Grabación dual de audio, transcripción local con Whisper, diarización y resúmenes IA.",
            ExeRelativePath = Path.Combine("apps", "ReunionNotesWin", "ReunionNotesWin.exe"),
            ProcessName = "ReunionNotesWin",
            AccentHex = "#FB7185",
            IconGlyph = "\uE720",
            DevSearchSubPaths =
            [
                Path.Combine("reunion-notes-windows", "dist", "ReunionNotesWin.exe"),
                Path.Combine("reunion-notes-windows", "bin", "Release", "net8.0-windows", "win-x64", "ReunionNotesWin.exe"),
                Path.Combine("reunion-notes-windows", "bin", "Release", "net8.0-windows", "ReunionNotesWin.exe")
            ]
        },
        new ToolApp
        {
            Id = "pomodoroglass",
            Name = "PomodoroGlass",
            Description = "Temporizador Pomodoro en bandeja del sistema con bloqueador de dominios y firewall.",
            ExeRelativePath = Path.Combine("apps", "PomodoroGlass", "PomodoroGlass.exe"),
            ProcessName = "PomodoroGlass",
            AccentHex = "#F59E0B",
            IconGlyph = "\uE916",
            DevSearchSubPaths =
            [
                Path.Combine("concentracion-pomodoro-windows", "dist", "PomodoroGlass", "PomodoroGlass.exe"),
                Path.Combine("concentracion-pomodoro-windows", "src", "PomodoroGlass.App", "bin", "Release", "net8.0-windows", "win-x64", "PomodoroGlass.exe"),
                Path.Combine("concentracion-pomodoro-windows", "src", "PomodoroGlass.App", "bin", "Release", "net8.0-windows", "PomodoroGlass.exe")
            ]
        },
        new ToolApp
        {
            Id = "taskbarglass",
            Name = "TaskbarGlass",
            Description = "Efecto vidrio esmerilado (Acrylic / Blur / Clear) para la barra de tareas de Windows 11.",
            ExeRelativePath = Path.Combine("apps", "TaskbarGlass", "TaskbarGlass.exe"),
            ProcessName = "TaskbarGlass",
            AccentHex = "#60A5FA",
            IconGlyph = "\uE790",
            DevSearchSubPaths =
            [
                Path.Combine("taskbar-glass-windows", "publish", "TaskbarGlass.exe"),
                Path.Combine("taskbar-glass-windows", "TaskbarGlass", "bin", "Release", "net8.0-windows10.0.22621.0", "win-x64", "TaskbarGlass.exe"),
                Path.Combine("taskbar-glass-windows", "TaskbarGlass", "bin", "Release", "net8.0-windows10.0.22621.0", "TaskbarGlass.exe")
            ]
        }
    ];

    public static void RefreshStatus(IEnumerable<ToolApp> tools)
    {
        var repoRoot = FindRepoRoot();

        foreach (var tool in tools)
        {
            var resolved = ResolveExecutablePath(tool, repoRoot);
            tool.ResolvedPath = resolved;
            tool.IsInstalled = resolved is not null;
            tool.IsRunning = Process.GetProcessesByName(tool.ProcessName).Length > 0;
        }
    }

    public static bool Launch(ToolApp tool, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(tool.ResolvedPath) || !File.Exists(tool.ResolvedPath))
        {
            error = $"No se encontró el ejecutable de {tool.Name}.";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = tool.ResolvedPath,
                WorkingDirectory = Path.GetDirectoryName(tool.ResolvedPath)!,
                UseShellExecute = true
            });
            tool.IsRunning = true;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void Stop(ToolApp tool)
    {
        foreach (var proc in Process.GetProcessesByName(tool.ProcessName))
        {
            try
            {
                if (!proc.CloseMainWindow())
                {
                    proc.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignorar procesos sin acceso o ya cerrados
            }
            finally
            {
                proc.Dispose();
            }
        }
        tool.IsRunning = Process.GetProcessesByName(tool.ProcessName).Length > 0;
    }

    private static string? ResolveExecutablePath(ToolApp tool, string? repoRoot)
    {
        var bundledPath = Path.Combine(AppContext.BaseDirectory, tool.ExeRelativePath);
        if (File.Exists(bundledPath))
        {
            return bundledPath;
        }

        if (repoRoot is not null)
        {
            foreach (var subPath in tool.DevSearchSubPaths)
            {
                var candidate = Path.Combine(repoRoot, subPath);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "mantenimiento-windows")) &&
                Directory.Exists(Path.Combine(dir.FullName, "smart-notch-windows")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }
}
