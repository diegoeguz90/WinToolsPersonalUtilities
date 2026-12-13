using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Wallpaper4x.Core.CLI;
using Wallpaper4x.Core.Native;

namespace Wallpaper4x.App;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--cli", StringComparer.OrdinalIgnoreCase) ||
            e.Args.Contains("--help", StringComparer.OrdinalIgnoreCase) ||
            e.Args.Contains("-h", StringComparer.OrdinalIgnoreCase))
        {
            WindowsDisplayInterop.AttachConsole(-1);
            int code = await CLIRunner.RunAsync(e.Args);
            Shutdown(code);
            return;
        }

        ShutdownMode = ShutdownMode.OnMainWindowClose;
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }
}
