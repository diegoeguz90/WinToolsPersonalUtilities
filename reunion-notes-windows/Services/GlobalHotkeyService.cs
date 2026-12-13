using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ReunionNotesWin.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;

    private const int HotkeyRecordId = 9001;
    private const int HotkeyMuteId = 9002;

    private const uint VkR = 0x52;
    private const uint VkM = 0x4D;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _source;
    private IntPtr _windowHandle;

    public event Action? ToggleRecordPressed;
    public event Action? ToggleMutePressed;

    public void Register(IntPtr windowHandle)
    {
        _windowHandle = windowHandle;
        _source = HwndSource.FromHwnd(windowHandle);
        _source?.AddHook(WndProc);

        RegisterHotKey(_windowHandle, HotkeyRecordId, ModControl | ModShift, VkR);
        RegisterHotKey(_windowHandle, HotkeyMuteId, ModControl | ModShift, VkM);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            int id = wParam.ToInt32();
            if (id == HotkeyRecordId)
            {
                ToggleRecordPressed?.Invoke();
                handled = true;
            }
            else if (id == HotkeyMuteId)
            {
                ToggleMutePressed?.Invoke();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_windowHandle != IntPtr.Zero)
        {
            UnregisterHotKey(_windowHandle, HotkeyRecordId);
            UnregisterHotKey(_windowHandle, HotkeyMuteId);
        }
        _source?.RemoveHook(WndProc);
        _source = null;
    }
}
