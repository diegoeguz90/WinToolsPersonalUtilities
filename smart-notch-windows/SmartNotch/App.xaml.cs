using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using SmartNotch.Core;
using SmartNotch.Managers;
using SmartNotch.Views;
using WpfApplication = System.Windows.Application;

namespace SmartNotch;

public partial class App : WpfApplication
{
    private const int HotkeyId = 9001;
    private Mutex? _singleInstanceMutex;
    private NotchViewModel? _viewModel;
    private NotchWindowController? _windowController;
    private NotifyIcon? _trayIcon;
    private SettingsWindow? _settingsWindow;
    private HwndSource? _hotkeySource;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "SmartNotch.Windows11.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _viewModel = new NotchViewModel();
        SetupTrayIcon();
        RegisterGlobalHotkey();

        _windowController = new NotchWindowController(_viewModel);
        _windowController.Start();

        await _viewModel.StartManagersAsync();
    }

    private void SetupTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Fijar / Desfijar Isla (Ctrl+Shift+I)", null, (_, _) => _viewModel?.TogglePin());
        menu.Items.Add("Preferencias...", null, (_, _) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Salir de SmartNotch", null, (_, _) => Shutdown());

        _trayIcon = new NotifyIcon
        {
            Text = "SmartNotch — Isla Dinámica",
            Icon = (!string.IsNullOrEmpty(Environment.ProcessPath)
                ? Icon.ExtractAssociatedIcon(Environment.ProcessPath)
                : null) ?? CreateTrayIcon(),
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, _) => _viewModel?.TogglePin();

        NotificationManager.Shared.FallbackBalloonNotifier = (title, message) =>
        {
            _trayIcon?.ShowBalloonTip(3500, title, message, ToolTipIcon.Info);
        };
    }

    public void OpenSettings()
    {
        if (_viewModel == null) return;

        if (_settingsWindow == null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(_viewModel);
            _settingsWindow.Show();
        }
        else
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }
            _settingsWindow.Activate();
        }
    }

    private void RegisterGlobalHotkey()
    {
        var parameters = new HwndSourceParameters("SmartNotchHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _hotkeySource = new HwndSource(parameters);
        _hotkeySource.AddHook(HotkeyWndProc);
        NativeMethods.RegisterHotKey(
            _hotkeySource.Handle,
            HotkeyId,
            NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT,
            NativeMethods.VK_I);
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            _viewModel?.TogglePin();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static Icon CreateTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(255, 18, 18, 22));
        using var borderPen = new Pen(Color.FromArgb(220, 255, 255, 255), 2f);
        using var pillBrush = new SolidBrush(Color.FromArgb(255, 96, 165, 250));

        g.FillRoundedRectangle(bgBrush, 2, 7, 28, 18, 9);
        g.DrawRoundedRectangle(borderPen, 2, 7, 28, 18, 9);
        g.FillEllipse(pillBrush, 8, 13, 6, 6);
        g.FillRoundedRectangle(new SolidBrush(Color.White), 17, 14, 8, 4, 2);

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_hotkeySource != null)
        {
            NativeMethods.UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
            _hotkeySource.Dispose();
        }
        _trayIcon?.Dispose();
        _windowController?.Dispose();
        _viewModel?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}

internal static class GraphicsExtensions
{
    public static void FillRoundedRectangle(this Graphics g, Brush brush, float x, float y, float width, float height, float radius)
    {
        using var path = CreateRoundedPath(x, y, width, height, radius);
        g.FillPath(brush, path);
    }

    public static void DrawRoundedRectangle(this Graphics g, Pen pen, float x, float y, float width, float height, float radius)
    {
        using var path = CreateRoundedPath(x, y, width, height, radius);
        g.DrawPath(pen, path);
    }

    private static GraphicsPath CreateRoundedPath(float x, float y, float width, float height, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
