using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using TaskbarGlass.Models;
using TaskbarGlass.Services;

namespace TaskbarGlass;

public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly TaskbarGlassService _service;
    private readonly GlassSettings _settings;
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly System.Windows.Forms.Timer _refreshTimer;

    private ToolStripMenuItem _enabledItem = null!;
    private ToolStripMenuItem _startupItem = null!;
    private readonly Dictionary<GlassStyle, ToolStripMenuItem> _styleItems = new();
    private readonly Dictionary<int, ToolStripMenuItem> _opacityItems = new();
    private readonly Dictionary<TintMode, ToolStripMenuItem> _tintItems = new();
    private readonly Dictionary<WindowBackdropMode, ToolStripMenuItem> _backdropItems = new();
    private readonly Dictionary<int, ToolStripMenuItem> _desktopIconsItems = new();

    public TrayApplicationContext(TaskbarGlassService service, GlassSettings settings)
    {
        _service = service;
        _settings = settings;
        _trayIcon = CreateGlassIcon();

        var menu = BuildContextMenu();
        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "TaskbarGlass — Vidrio esmerilado",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => ToggleEnabled();

        _refreshTimer = new System.Windows.Forms.Timer
        {
            Interval = Math.Clamp(_settings.RefreshIntervalMs, 50, 2000)
        };
        _refreshTimer.Tick += (_, _) =>
        {
            if (_settings.Enabled)
            {
                _service.Apply(_settings);
            }
        };

        SystemEvents.DisplaySettingsChanged += OnSystemChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        UpdateMenuChecks();
        ApplyCurrentSettings();
        if (_settings.Enabled)
        {
            _refreshTimer.Start();
        }
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        var header = new ToolStripMenuItem("TaskbarGlass v1.1") { Enabled = false };
        menu.Items.Add(header);
        menu.Items.Add(new ToolStripSeparator());

        _enabledItem = new ToolStripMenuItem("Efecto activo", null, (_, _) => ToggleEnabled());
        menu.Items.Add(_enabledItem);

        // Estilo
        var styleMenu = new ToolStripMenuItem("Estilo de vidrio");
        AddStyleOption(styleMenu, "Vidrio esmerilado (Acrylic)", GlassStyle.Acrylic);
        AddStyleOption(styleMenu, "Desenfoque suave (Blur)", GlassStyle.Blur);
        AddStyleOption(styleMenu, "Cristal transparente (Clear)", GlassStyle.Clear);
        menu.Items.Add(styleMenu);

        // Transparencia
        var opacityMenu = new ToolStripMenuItem("Transparencia");
        AddOpacityOption(opacityMenu, "Solo desenfoque (0%)", 0);
        AddOpacityOption(opacityMenu, "Muy sutil (10%)", 10);
        AddOpacityOption(opacityMenu, "Equilibrado (20%)", 20);
        menu.Items.Add(opacityMenu);

        // Tinte
        var tintMenu = new ToolStripMenuItem("Tinte");
        AddTintOption(tintMenu, "Automático (tema Windows)", TintMode.Auto);
        AddTintOption(tintMenu, "Oscuro", TintMode.Dark);
        AddTintOption(tintMenu, "Claro", TintMode.Light);
        menu.Items.Add(tintMenu);

        menu.Items.Add(new ToolStripSeparator());

        // Ventanas (DWM Backdrop)
        var backdropMenu = new ToolStripMenuItem("Ventanas (DWM Backdrop)");
        AddBackdropOption(backdropMenu, "Desactivado", WindowBackdropMode.Off);
        AddBackdropOption(backdropMenu, "Color de la barra de tareas", WindowBackdropMode.Acrylic);
        AddBackdropOption(backdropMenu, "Mica (Windows 11)", WindowBackdropMode.Mica);
        AddBackdropOption(backdropMenu, "Mica Alt (Pestañas)", WindowBackdropMode.MicaAlt);
        menu.Items.Add(backdropMenu);

        // Iconos del escritorio
        var desktopIconsMenu = new ToolStripMenuItem("Iconos del escritorio");
        AddDesktopIconsOption(desktopIconsMenu, "Normal (100%)", 100);
        AddDesktopIconsOption(desktopIconsMenu, "Atenuado (75%)", 75);
        AddDesktopIconsOption(desktopIconsMenu, "Suave (50%)", 50);
        menu.Items.Add(desktopIconsMenu);

        menu.Items.Add(new ToolStripSeparator());

        _startupItem = new ToolStripMenuItem("Iniciar con Windows", null, (_, _) => ToggleStartup());
        menu.Items.Add(_startupItem);

        menu.Items.Add(new ToolStripMenuItem("Salir (restaurar barra)", null, (_, _) => ExitApplication()));

        return menu;
    }

    private void AddStyleOption(ToolStripMenuItem parent, string label, GlassStyle style)
    {
        var item = new ToolStripMenuItem(label, null, (_, _) =>
        {
            _settings.Style = style;
            SaveAndApply();
        });
        _styleItems[style] = item;
        parent.DropDownItems.Add(item);
    }

    private void AddOpacityOption(ToolStripMenuItem parent, string label, int opacity)
    {
        var item = new ToolStripMenuItem(label, null, (_, _) =>
        {
            _settings.OpacityPercent = opacity;
            SaveAndApply();
        });
        _opacityItems[opacity] = item;
        parent.DropDownItems.Add(item);
    }

    private void AddTintOption(ToolStripMenuItem parent, string label, TintMode tint)
    {
        var item = new ToolStripMenuItem(label, null, (_, _) =>
        {
            _settings.Tint = tint;
            SaveAndApply();
        });
        _tintItems[tint] = item;
        parent.DropDownItems.Add(item);
    }

    private void AddBackdropOption(ToolStripMenuItem parent, string label, WindowBackdropMode mode)
    {
        var item = new ToolStripMenuItem(label, null, (_, _) =>
        {
            _settings.WindowBackdrop = mode;
            SaveAndApply();
        });
        _backdropItems[mode] = item;
        parent.DropDownItems.Add(item);
    }

    private void AddDesktopIconsOption(ToolStripMenuItem parent, string label, int opacityPercent)
    {
        var item = new ToolStripMenuItem(label, null, (_, _) =>
        {
            _settings.DesktopIconsOpacityPercent = opacityPercent;
            SaveAndApply();
        });
        _desktopIconsItems[opacityPercent] = item;
        parent.DropDownItems.Add(item);
    }

    private void ToggleEnabled()
    {
        _settings.Enabled = !_settings.Enabled;
        if (_settings.Enabled)
        {
            _refreshTimer.Start();
        }
        else
        {
            _refreshTimer.Stop();
        }

        SaveAndApply();
    }

    private void ToggleStartup()
    {
        var next = !StartupService.IsEnabled();
        StartupService.SetEnabled(next);
        UpdateMenuChecks();
    }

    private void SaveAndApply()
    {
        SettingsStore.Save(_settings);
        UpdateMenuChecks();
        ApplyCurrentSettings();
    }

    private void ApplyCurrentSettings()
    {
        if (_settings.Enabled)
        {
            _service.Apply(_settings);
        }
        else
        {
            _service.Restore();
        }
    }

    private void UpdateMenuChecks()
    {
        _enabledItem.Checked = _settings.Enabled;
        _startupItem.Checked = StartupService.IsEnabled();

        foreach (var (style, item) in _styleItems)
        {
            item.Checked = _settings.Style == style;
        }

        foreach (var (opacity, item) in _opacityItems)
        {
            item.Checked = _settings.OpacityPercent == opacity;
        }

        foreach (var (tint, item) in _tintItems)
        {
            item.Checked = _settings.Tint == tint;
        }

        foreach (var (mode, item) in _backdropItems)
        {
            item.Checked = _settings.WindowBackdrop == mode;
        }

        foreach (var (opacity, item) in _desktopIconsItems)
        {
            item.Checked = _settings.DesktopIconsOpacityPercent == opacity;
        }
    }

    private void OnSystemChanged(object? sender, EventArgs e) => ApplyCurrentSettings();

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
        {
            ApplyCurrentSettings();
        }
    }

    private void ExitApplication()
    {
        _refreshTimer.Stop();
        _service.Restore();
        _notifyIcon.Visible = false;
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.DisplaySettingsChanged -= OnSystemChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _refreshTimer.Stop();
            _refreshTimer.Dispose();
            _service.Restore();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _trayIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint hIcon);

    private static Icon CreateGlassIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new LinearGradientBrush(
                new Rectangle(2, 2, 28, 28),
                Color.FromArgb(230, 120, 200, 255),
                Color.FromArgb(220, 70, 130, 220),
                45f);
            using var path = RoundedRect(new Rectangle(2, 2, 28, 28), 7);
            g.FillPath(bgBrush, path);

            using var borderPen = new Pen(Color.FromArgb(210, 255, 255, 255), 1.6f);
            g.DrawPath(borderPen, path);

            // Mini taskbar bar at bottom of icon
            using var barBrush = new SolidBrush(Color.FromArgb(190, 255, 255, 255));
            using var barPath = RoundedRect(new Rectangle(6, 20, 20, 5), 2);
            g.FillPath(barBrush, barPath);
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
