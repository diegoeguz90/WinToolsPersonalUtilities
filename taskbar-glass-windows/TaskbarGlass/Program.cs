using TaskbarGlass.Models;
using TaskbarGlass.Native;
using TaskbarGlass.Services;

namespace TaskbarGlass;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var nativeApi = new Win32TaskbarApi();

        if (args.Contains("--restore", StringComparer.OrdinalIgnoreCase))
        {
            new TaskbarGlassService(nativeApi).Restore();
            return;
        }

        using var mutex = new Mutex(initiallyOwned: true, "TaskbarGlass_SingleInstance_Mutex", out var isNewInstance);
        if (!isNewInstance)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        var settings = SettingsStore.Load();
        var service = new TaskbarGlassService(nativeApi);
        using var context = new TrayApplicationContext(service, settings);
        Application.Run(context);
    }
}
