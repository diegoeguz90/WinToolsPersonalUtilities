using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace CleanWin.App.Helpers;

/// <summary>
/// Applies Windows 11 native Mica backdrop, dark/light titlebar, and matching Fluent color tokens.
/// </summary>
public static class Windows11ThemeHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtMainWindow = 2; // Mica

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static bool IsDarkModeEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
                return val == 0;
        }
        catch
        {
            // Fallback to light mode
        }
        return false;
    }

    public static void ApplyAppTheme(Application app)
    {
        bool dark = IsDarkModeEnabled();
        var res = app.Resources;

        if (dark)
        {
            res["WindowBgBrush"] = new SolidColorBrush(Color.FromRgb(32, 32, 32));
            res["SidebarBgBrush"] = new SolidColorBrush(Color.FromRgb(28, 28, 28));
            res["CardBgBrush"] = new SolidColorBrush(Color.FromRgb(43, 43, 43));
            res["CardBorderBrush"] = new SolidColorBrush(Color.FromRgb(60, 60, 60));
            res["PrimaryTextBrush"] = new SolidColorBrush(Color.FromRgb(243, 243, 243));
            res["SecondaryTextBrush"] = new SolidColorBrush(Color.FromRgb(175, 175, 175));
            res["HoverBgBrush"] = new SolidColorBrush(Color.FromRgb(54, 54, 54));
            res["SelectedNavBrush"] = new SolidColorBrush(Color.FromRgb(0, 90, 158));
            res["AccentBrush"] = new SolidColorBrush(Color.FromRgb(96, 205, 255));
            res["AccentButtonBrush"] = new SolidColorBrush(Color.FromRgb(0, 120, 212));
        }
        else
        {
            res["WindowBgBrush"] = new SolidColorBrush(Color.FromRgb(243, 243, 243));
            res["SidebarBgBrush"] = new SolidColorBrush(Color.FromRgb(236, 236, 236));
            res["CardBgBrush"] = new SolidColorBrush(Color.FromRgb(255, 255, 255));
            res["CardBorderBrush"] = new SolidColorBrush(Color.FromRgb(225, 225, 225));
            res["PrimaryTextBrush"] = new SolidColorBrush(Color.FromRgb(27, 27, 27));
            res["SecondaryTextBrush"] = new SolidColorBrush(Color.FromRgb(96, 96, 96));
            res["HoverBgBrush"] = new SolidColorBrush(Color.FromRgb(230, 230, 230));
            res["SelectedNavBrush"] = new SolidColorBrush(Color.FromRgb(0, 120, 212));
            res["AccentBrush"] = new SolidColorBrush(Color.FromRgb(0, 103, 192));
            res["AccentButtonBrush"] = new SolidColorBrush(Color.FromRgb(0, 120, 212));
        }
    }

    public static void ApplyWindowBackdrop(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            int darkMode = IsDarkModeEnabled() ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

            int backdrop = DwmsbtMainWindow;
            _ = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows builds
        }
    }
}
