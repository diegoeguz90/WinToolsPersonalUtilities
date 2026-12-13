using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PomodoroGlass.App.Helpers;
using PomodoroGlass.App.Managers;
using PomodoroGlass.Core.IPC;
using PomodoroGlass.Core.Models;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace PomodoroGlass.App;

public partial class MainWindow : Window
{
    private readonly PomodoroManager _manager;
    private bool _isInitializingControls;

    public MainWindow(PomodoroManager manager)
    {
        InitializeComponent();
        _manager = manager;

        SourceInitialized += (_, _) => NativeGlassHelper.ApplyGlassBackdrop(this);

        DomainsList.ItemsSource = _manager.Domains;
        _manager.PropertyChanged += OnManagerPropertyChanged;
        _manager.Blocker.PropertyChanged += OnBlockerPropertyChanged;

        SyncAllViews();
    }

    public void PositionNearTray()
    {
        Rect workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 12;
        Top = workArea.Bottom - Height - 12;
    }

    private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void MinimizeToTray_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void SelectTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || !int.TryParse(btn.Tag?.ToString(), out int tabIndex))
        {
            return;
        }

        TimerView.Visibility = tabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        DomainsView.Visibility = tabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = tabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

        Brush activeBg = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
        Brush inactiveBg = Brushes.Transparent;

        TabTimerBtn.Background = tabIndex == 0 ? activeBg : inactiveBg;
        TabDomainsBtn.Background = tabIndex == 1 ? activeBg : inactiveBg;
        TabSettingsBtn.Background = tabIndex == 2 ? activeBg : inactiveBg;
    }

    private async void PhaseSelect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn &&
            Enum.TryParse(btn.Tag?.ToString(), out PomodoroPhase phase))
        {
            await _manager.SelectPhaseAsync(phase);
        }
    }

    private async void PrimaryAction_Click(object sender, RoutedEventArgs e)
    {
        await _manager.ToggleStartPauseAsync();
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        await _manager.ResetAsync();
    }

    private async void Skip_Click(object sender, RoutedEventArgs e)
    {
        await _manager.SkipPhaseAsync();
    }

    private void AddDomain_Click(object sender, RoutedEventArgs e)
    {
        AddDomainFromInput();
    }

    private void DomainInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddDomainFromInput();
        }
    }

    private void AddDomainFromInput()
    {
        if (_manager.TryAddDomain(DomainInputBox.Text, out string? error))
        {
            DomainInputBox.Clear();
            DomainErrorText.Visibility = Visibility.Collapsed;
        }
        else
        {
            DomainErrorText.Text = error ?? "Dominio inválido.";
            DomainErrorText.Visibility = Visibility.Visible;
        }
    }

    private void ToggleDomain_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox cb && cb.Tag is BlockedDomain domain)
        {
            _manager.ToggleDomain(domain);
        }
    }

    private void RemoveDomain_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is BlockedDomain domain)
        {
            _manager.RemoveDomain(domain);
        }
    }

    private void AdjustSetting_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string tag)
        {
            return;
        }

        string[] parts = tag.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out int delta))
        {
            return;
        }

        _manager.UpdateSettings(s =>
        {
            switch (parts[0])
            {
                case "Focus":
                    s.FocusMinutes = Math.Clamp(s.FocusMinutes + delta, 1, 120);
                    break;
                case "Short":
                    s.ShortBreakMinutes = Math.Clamp(s.ShortBreakMinutes + delta, 1, 60);
                    break;
                case "Long":
                    s.LongBreakMinutes = Math.Clamp(s.LongBreakMinutes + delta, 1, 90);
                    break;
                case "Cycles":
                    s.CyclesBeforeLongBreak = Math.Clamp(s.CyclesBeforeLongBreak + delta, 1, 10);
                    break;
            }
        });

        SyncSettingsControls();
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializingControls || _manager is null)
        {
            return;
        }

        _manager.UpdateSettings(s => s.SoundVolume = (float)e.NewValue);
    }

    private void AudioToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializingControls)
        {
            return;
        }

        _manager.UpdateSettings(s =>
        {
            s.IsMuted = MuteToggle.IsChecked == true;
            s.TickTockEnabled = TickToggle.IsChecked == true;
            s.TransitionSoundsEnabled = TransitionToggle.IsChecked == true;
            s.SystemNotificationsEnabled = NotificationsToggle.IsChecked == true;
        });
    }

    private async void AuthorizeService_Click(object sender, RoutedEventArgs e)
    {
        AuthorizeServiceBtn.IsEnabled = false;
        ServiceFeedbackText.Text = "Solicitando autorización de administrador...";
        ServiceFeedbackText.Visibility = Visibility.Visible;

        bool ok = await _manager.Blocker.InstallOrStartServiceAsync();
        ServiceFeedbackText.Text = ok
            ? "Servicio autorizado y en ejecución."
            : (_manager.Blocker.LastError ?? "No se pudo autorizar el servicio.");

        AuthorizeServiceBtn.IsEnabled = true;
        SyncBlockerStatus();
    }

    private async void DisableDoh_Click(object sender, RoutedEventArgs e)
    {
        DisableDohBtn.IsEnabled = false;
        BlockerResponse resp = await _manager.Blocker.DisableBrowserDohAsync();
        ServiceFeedbackText.Visibility = Visibility.Visible;

        if (resp.Success)
        {
            string list = resp.AffectedBrowsers.Count > 0
                ? string.Join(", ", resp.AffectedBrowsers)
                : "Chrome, Edge, Brave";
            ServiceFeedbackText.Text = $"DoH desactivado por política en: {list}. Reinicia el navegador si ya estaba abierto.";
        }
        else
        {
            ServiceFeedbackText.Text = resp.ErrorMessage ?? "No se pudo aplicar la política DoH.";
        }

        DisableDohBtn.IsEnabled = true;
    }

    private void OnManagerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Dispatcher.InvokeAsync(SyncTimerView);
    }

    private void OnBlockerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Dispatcher.InvokeAsync(SyncBlockerStatus);
    }

    private void SyncAllViews()
    {
        SyncTimerView();
        SyncSettingsControls();
        SyncBlockerStatus();
    }

    private void SyncTimerView()
    {
        PhaseTitleText.Text = _manager.PhaseTitle;
        CountdownText.Text = _manager.FormattedTime;
        CycleText.Text = _manager.CycleDisplayText;
        PrimaryActionBtn.Content = _manager.PrimaryActionText;

        Color accent = _manager.CurrentPhase switch
        {
            PomodoroPhase.Focus => Color.FromRgb(0xF4, 0x3F, 0x5E),
            PomodoroPhase.ShortBreak => Color.FromRgb(0x2D, 0xD4, 0xBF),
            PomodoroPhase.LongBreak => Color.FromRgb(0x63, 0x66, 0xF1),
            _ => Color.FromRgb(0xF4, 0x3F, 0x5E)
        };

        SolidColorBrush accentBrush = new(accent);
        ProgressArc.Stroke = accentBrush;
        PrimaryActionBtn.Background = accentBrush;

        Brush activePhaseBg = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        Brush inactivePhaseBg = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        PhaseFocusBtn.Background = _manager.CurrentPhase == PomodoroPhase.Focus ? activePhaseBg : inactivePhaseBg;
        PhaseShortBtn.Background = _manager.CurrentPhase == PomodoroPhase.ShortBreak ? activePhaseBg : inactivePhaseBg;
        PhaseLongBtn.Background = _manager.CurrentPhase == PomodoroPhase.LongBreak ? activePhaseBg : inactivePhaseBg;

        UpdateProgressRing(_manager.Progress);
    }

    private void UpdateProgressRing(double progress)
    {
        double clamped = Math.Clamp(progress, 0.0, 0.9999);
        if (clamped <= 0.001)
        {
            ProgressArc.Data = Geometry.Empty;
            return;
        }

        const double radius = 100.0;
        const double center = 105.0;
        double angleRad = (clamped * 360.0 - 90.0) * Math.PI / 180.0;

        Point startPoint = new(center, center - radius);
        Point endPoint = new(
            center + radius * Math.Cos(angleRad),
            center + radius * Math.Sin(angleRad));

        bool isLargeArc = clamped > 0.5;

        PathFigure figure = new() { StartPoint = startPoint };
        figure.Segments.Add(new ArcSegment
        {
            Point = endPoint,
            Size = new Size(radius, radius),
            IsLargeArc = isLargeArc,
            SweepDirection = SweepDirection.Clockwise
        });

        PathGeometry geometry = new();
        geometry.Figures.Add(figure);
        ProgressArc.Data = geometry;
    }

    private void SyncSettingsControls()
    {
        _isInitializingControls = true;
        try
        {
            FocusMinText.Text = _manager.Settings.FocusMinutes.ToString();
            ShortMinText.Text = _manager.Settings.ShortBreakMinutes.ToString();
            LongMinText.Text = _manager.Settings.LongBreakMinutes.ToString();
            CyclesText.Text = _manager.Settings.CyclesBeforeLongBreak.ToString();

            VolumeSlider.Value = _manager.Settings.SoundVolume;
            MuteToggle.IsChecked = _manager.Settings.IsMuted;
            TickToggle.IsChecked = _manager.Settings.TickTockEnabled;
            TransitionToggle.IsChecked = _manager.Settings.TransitionSoundsEnabled;
            NotificationsToggle.IsChecked = _manager.Settings.SystemNotificationsEnabled;
        }
        finally
        {
            _isInitializingControls = false;
        }
    }

    private void SyncBlockerStatus()
    {
        ServiceStatusLabel.Text = _manager.Blocker.ServiceStatusText;

        if (!_manager.Blocker.IsServiceReady)
        {
            BlockerDot.Fill = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
            BlockerStatusPillText.Text = "Servicio de bloqueo no autorizado (ver Ajustes)";
        }
        else if (_manager.Blocker.IsBlockingActive)
        {
            BlockerDot.Fill = new SolidColorBrush(Color.FromRgb(0xF4, 0x3F, 0x5E));
            BlockerStatusPillText.Text = $"Bloqueo activo ({_manager.Blocker.BlockedDomainCount} dominios)";
        }
        else
        {
            BlockerDot.Fill = new SolidColorBrush(Color.FromRgb(0x2D, 0xD4, 0xBF));
            BlockerStatusPillText.Text = "Bloqueo en espera (solo durante Enfoque)";
        }
    }
}
