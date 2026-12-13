using System.Windows;
using CleanWin.App.Helpers;

namespace CleanWin.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Windows11ThemeHelper.ApplyAppTheme(this);
    }
}
