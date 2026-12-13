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
    bool IsSystemLightTheme();
    bool IsWindowValid(nint hwnd);
}

public sealed class Win32TaskbarApi : ITaskbarNativeApi
{
    private const int WCA_ACCENT_POLICY = 19;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x00000002;

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint hWnd);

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
