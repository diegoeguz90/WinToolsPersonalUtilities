using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using PomodoroGlass.App.Managers;
using PomodoroGlass.Core.Models;
using Forms = System.Windows.Forms;

namespace PomodoroGlass.App;

public partial class App : System.Windows.Application
{
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _trayIconHandle;
    private MainWindow? _mainWindow;

    private SoundManager? _soundManager;
    private NotificationManager? _notificationManager;
    private BlockerClient? _blockerClient;
    private PomodoroManager? _pomodoroManager;

    private Forms.ToolStripMenuItem? _toggleItem;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _soundManager = new SoundManager();
        _notificationManager = new NotificationManager();
        _blockerClient = new BlockerClient();
        _pomodoroManager = new PomodoroManager(_soundManager, _notificationManager, _blockerClient);
        _pomodoroManager.PropertyChanged += OnPomodoroPropertyChanged;

        SetupTrayIcon();
        _notificationManager.AttachTrayIcon(_trayIcon!);

        _mainWindow = new MainWindow(_pomodoroManager);
        _mainWindow.PositionNearTray();
        _mainWindow.Show();

        await _pomodoroManager.InitializeAsync();
        UpdateTrayTooltip();
    }

    private void SetupTrayIcon()
    {
        _trayIconHandle = (!string.IsNullOrEmpty(Environment.ProcessPath)
            ? Icon.ExtractAssociatedIcon(Environment.ProcessPath)
            : null) ?? CreateGlassTrayIcon();

        _toggleItem = new Forms.ToolStripMenuItem("Iniciar", null, async (_, _) =>
        {
            if (_pomodoroManager is not null)
            {
                await _pomodoroManager.ToggleStartPauseAsync();
            }
        });

        Forms.ContextMenuStrip menu = new();
        menu.Items.Add("Abrir / Ocultar", null, (_, _) => ToggleMainWindow());
        menu.Items.Add(_toggleItem);
        menu.Items.Add("Reiniciar", null, async (_, _) =>
        {
            if (_pomodoroManager is not null)
            {
                await _pomodoroManager.ResetAsync();
            }
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Salir", null, async (_, _) => await ExitApplicationAsync());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _trayIconHandle,
            Text = "Pomodoro Glass",
            Visible = true,
            ContextMenuStrip = menu
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                ToggleMainWindow();
            }
        };
    }

    private void ToggleMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (_mainWindow.IsVisible)
        {
            _mainWindow.Hide();
        }
        else
        {
            _mainWindow.PositionNearTray();
            _mainWindow.Show();
            _mainWindow.Activate();
        }
    }

    private void OnPomodoroPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PomodoroManager.FormattedTime) or nameof(PomodoroManager.IsRunning) or nameof(PomodoroManager.CurrentPhase))
        {
            UpdateTrayTooltip();
        }
    }

    private void UpdateTrayTooltip()
    {
        if (_trayIcon is null || _pomodoroManager is null)
        {
            return;
        }

        string status = _pomodoroManager.IsRunning ? "En curso" : "Pausado";
        string text = $"Pomodoro Glass • {_pomodoroManager.FormattedTime} ({_pomodoroManager.PhaseTitle} - {status})";
        _trayIcon.Text = text.Length > 63 ? text[..63] : text;

        if (_toggleItem is not null)
        {
            _toggleItem.Text = _pomodoroManager.IsRunning ? "Pausar" : "Iniciar";
        }
    }

    private async Task ExitApplicationAsync()
    {
        if (_pomodoroManager is not null)
        {
            _pomodoroManager.Pause();
            _pomodoroManager.SaveState();
        }

        if (_blockerClient is not null && _blockerClient.IsServiceReady)
        {
            await _blockerClient.ClearBlockAsync();
        }

        _pomodoroManager?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _trayIconHandle?.Dispose();
        Shutdown();
    }

    private static Icon CreateGlassTrayIcon()
    {
        using Bitmap bmp = new(32, 32);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using SolidBrush bgBrush = new(Color.FromArgb(240, 24, 28, 38));
        g.FillEllipse(bgBrush, 2, 2, 28, 28);

        using Pen ringPen = new(Color.FromArgb(255, 244, 63, 94), 3.2f);
        g.DrawArc(ringPen, 5, 5, 22, 22, -90, 270);

        using SolidBrush dotBrush = new(Color.FromArgb(255, 45, 212, 191));
        g.FillEllipse(dotBrush, 13, 13, 6, 6);

        return Icon.FromHandle(bmp.GetHicon());
    }
}
