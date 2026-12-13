using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TaskbarGlass.Native;

public enum AccentState
{
    ACCENT_DISABLED = 0,
    ACCENT_ENABLE_GRADIENT = 1,
    ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
    ACCENT_ENABLE_BLURBEHIND = 3,
    ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
    ACCENT_INVALID_STATE = 5
}

[StructLayout(LayoutKind.Sequential)]
internal struct AccentPolicy
{
    public AccentState AccentState;
    public uint AccentFlags;
    public uint GradientColor;
    public uint AnimationId;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WindowCompositionAttributeData
{
    public int Attribute;
    public nint Data;
    public int SizeOfData;
}

public interface ITaskbarNativeApi
{
    IReadOnlyList<nint> FindTaskbarWindows();
    bool SetAccentPolicy(nint hwnd, AccentState state, uint gradientColor, uint accentFlags = 2);
    bool SetWindowOpacity(nint hwnd, byte alpha);
    nint FindDesktopIconsWindow();
    IReadOnlyList<nint> FindEligibleAppWindows();
    bool SetWindowBackdrop(nint hwnd, int backdropType);
    bool SetWindowCaptionColor(nint hwnd, uint colorRefOrDefault);
    bool SetWindowTextColor(nint hwnd, uint colorRefOrDefault);
    bool SetWindowImmersiveDarkMode(nint hwnd, bool dark);
    uint? GetTaskbarWallpaperSampleColorRef();
    bool IsSystemLightTheme();
    bool IsWindowValid(nint hwnd);
}

public sealed class Win32TaskbarApi : ITaskbarNativeApi
{
    private const int WCA_ACCENT_POLICY = 19;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const uint LWA_ALPHA = 0x00000002;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private static readonly HashSet<string> ExcludedWindowClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Progman",
        "WorkerW",
        "Windows.UI.Core.CoreWindow",
        "TaskListThumbnailWnd",
        "NotifyIconOverflowWindow"
    };

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint FindWindowEx(nint hWndParent, nint hWndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(nint hWnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int dwAttribute, ref uint pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowCompositionAttribute(nint hwnd, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(nint hwnd, uint crKey, byte bAlpha, uint dwFlags);

    public IReadOnlyList<nint> FindTaskbarWindows()
    {
        var handles = new List<nint>();

        var primary = FindWindow("Shell_TrayWnd", null);
        if (primary != nint.Zero)
        {
            handles.Add(primary);
        }

        EnumWindows((hwnd, _) =>
        {
            var sb = new StringBuilder(64);
            if (GetClassName(hwnd, sb, sb.Capacity) > 0)
            {
                var cls = sb.ToString();
                if (string.Equals(cls, "Shell_SecondaryTrayWnd", StringComparison.Ordinal))
                {
                    handles.Add(hwnd);
                }
            }
            return true;
        }, nint.Zero);

        return handles;
    }

    public bool SetAccentPolicy(nint hwnd, AccentState state, uint gradientColor, uint accentFlags = 2)
    {
        if (hwnd == nint.Zero || !IsWindow(hwnd))
        {
            return false;
        }

        var accent = new AccentPolicy
        {
            AccentState = state,
            AccentFlags = accentFlags,
            GradientColor = gradientColor,
            AnimationId = 0
        };

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WCA_ACCENT_POLICY,
                Data = ptr,
                SizeOfData = size
            };
            return SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public bool SetWindowOpacity(nint hwnd, byte alpha)
    {
        if (hwnd == nint.Zero || !IsWindow(hwnd))
        {
            return false;
        }

        var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        if (alpha < 255)
        {
            if ((exStyle & WS_EX_LAYERED) == 0)
            {
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_LAYERED);
            }
            return SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA);
        }

        var ok = true;
        if ((exStyle & WS_EX_LAYERED) != 0)
        {
            ok = SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle & ~WS_EX_LAYERED);
        }
        return ok;
    }

    public nint FindDesktopIconsWindow()
    {
        var progman = FindWindow("Progman", null);
        if (progman != nint.Zero)
        {
            var defView = FindWindowEx(progman, nint.Zero, "SHELLDLL_DefView", null);
            if (defView != nint.Zero)
            {
                var listView = FindWindowEx(defView, nint.Zero, "SysListView32", null);
                if (listView != nint.Zero)
                {
                    return listView;
                }
            }
        }

        nint found = nint.Zero;
        EnumWindows((hwnd, _) =>
        {
            var sb = new StringBuilder(32);
            if (GetClassName(hwnd, sb, sb.Capacity) > 0 &&
                string.Equals(sb.ToString(), "WorkerW", StringComparison.Ordinal))
            {
                var defView = FindWindowEx(hwnd, nint.Zero, "SHELLDLL_DefView", null);
                if (defView != nint.Zero)
                {
                    var listView = FindWindowEx(defView, nint.Zero, "SysListView32", null);
                    if (listView != nint.Zero)
                    {
                        found = listView;
                        return false;
                    }
                }
            }
            return true;
        }, nint.Zero);

        return found;
    }

    public IReadOnlyList<nint> FindEligibleAppWindows()
    {
        var handles = new List<nint>();
        EnumWindows((hwnd, _) =>
        {
            if (IsEligibleAppWindow(hwnd))
            {
                handles.Add(hwnd);
            }
            return true;
        }, nint.Zero);
        return handles;
    }

    public bool SetWindowBackdrop(nint hwnd, int backdropType)
    {
        if (hwnd == nint.Zero || !IsWindow(hwnd))
        {
            return false;
        }

        return DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int)) == 0;
    }

    public bool SetWindowCaptionColor(nint hwnd, uint colorRefOrDefault)
    {
        if (hwnd == nint.Zero || !IsWindow(hwnd))
        {
            return false;
        }

        return DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref colorRefOrDefault, sizeof(uint)) == 0;
    }

    public bool SetWindowTextColor(nint hwnd, uint colorRefOrDefault)
    {
        if (hwnd == nint.Zero || !IsWindow(hwnd))
        {
            return false;
        }

        return DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref colorRefOrDefault, sizeof(uint)) == 0;
    }

    public bool SetWindowImmersiveDarkMode(nint hwnd, bool dark)
    {
        if (hwnd == nint.Zero || !IsWindow(hwnd))
        {
            return false;
        }

        var value = dark ? 1 : 0;
        return DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) == 0;
    }

    private static bool IsEligibleAppWindow(nint hwnd)
    {
        if (hwnd == nint.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
        {
            return false;
        }

        if ((GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0)
        {
            return false;
        }

        if (GetWindowTextLength(hwnd) == 0)
        {
            return false;
        }

        var sb = new StringBuilder(64);
        if (GetClassName(hwnd, sb, sb.Capacity) > 0 && ExcludedWindowClasses.Contains(sb.ToString()))
        {
            return false;
        }

        return true;
    }

    private string? _cachedWallpaperPath;
    private DateTime _cachedWallpaperWriteUtc;
    private uint? _cachedWallpaperColorRef;

    public uint? GetTaskbarWallpaperSampleColorRef()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            var path = key?.GetValue("WallPaper") as string;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            var writeUtc = File.GetLastWriteTimeUtc(path);
            if (string.Equals(_cachedWallpaperPath, path, StringComparison.OrdinalIgnoreCase) &&
                _cachedWallpaperWriteUtc == writeUtc &&
                _cachedWallpaperColorRef.HasValue)
            {
                return _cachedWallpaperColorRef;
            }

            using var img = System.Drawing.Image.FromFile(path);
            using var bmp = new System.Drawing.Bitmap(img, new System.Drawing.Size(32, 32));
            long sumR = 0, sumG = 0, sumB = 0;
            var count = 0;

            // Sample bottom 15% of the wallpaper where the taskbar sits
            for (var y = 27; y < 32; y++)
            {
                for (var x = 2; x < 30; x += 2)
                {
                    var px = bmp.GetPixel(x, y);
                    sumR += px.R;
                    sumG += px.G;
                    sumB += px.B;
                    count++;
                }
            }

            if (count == 0)
            {
                return null;
            }

            var r = (byte)(sumR / count);
            var g = (byte)(sumG / count);
            var b = (byte)(sumB / count);
            var colorRef = ((uint)b << 16) | ((uint)g << 8) | r;

            _cachedWallpaperPath = path;
            _cachedWallpaperWriteUtc = writeUtc;
            _cachedWallpaperColorRef = colorRef;
            return colorRef;
        }
        catch
        {
            return null;
        }
    }

    public bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("SystemUsesLightTheme");
            return val is int i && i == 1;
        }
        catch
        {
            return false;
        }
    }

    public bool IsWindowValid(nint hwnd) => hwnd != nint.Zero && IsWindow(hwnd);
}
