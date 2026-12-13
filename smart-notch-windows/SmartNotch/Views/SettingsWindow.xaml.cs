using System.Windows;
using System.Windows.Controls;
using SmartNotch.Core;
using SmartNotch.Managers;

namespace SmartNotch.Views;

public partial class SettingsWindow : Window
{
    private readonly NotchViewModel _viewModel;
    private bool _initializing = true;

    public SettingsWindow(NotchViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        LoadValues();
        _initializing = false;
    }

    private void LoadValues()
    {
        MusicCheck.IsChecked = _viewModel.IsModuleEnabled(NotchModuleID.Music);
        ShelfCheck.IsChecked = _viewModel.IsModuleEnabled(NotchModuleID.Shelf);
        ClipboardCheck.IsChecked = _viewModel.IsModuleEnabled(NotchModuleID.Clipboard);
        TimerCheck.IsChecked = _viewModel.IsModuleEnabled(NotchModuleID.Timer);
        SystemCheck.IsChecked = _viewModel.IsModuleEnabled(NotchModuleID.System);

        ScreenModeCombo.SelectedIndex = _viewModel.ScreenDisplayMode == ScreenDisplayMode.AllScreens ? 1 : 0;
        HoverDelaySlider.Value = _viewModel.HoverDelay;
        HoverDelayLabel.Text = $"{_viewModel.HoverDelay:0.00} s";
        LaunchAtLoginCheck.IsChecked = _viewModel.LaunchAtLogin;
        NotificationsCheck.IsChecked = NotificationManager.Shared.IsSystemNotificationsEnabled;
    }

    private void OnModuleCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        if (ReferenceEquals(sender, MusicCheck)) _viewModel.SetModuleEnabled(NotchModuleID.Music, MusicCheck.IsChecked == true);
        else if (ReferenceEquals(sender, ShelfCheck)) _viewModel.SetModuleEnabled(NotchModuleID.Shelf, ShelfCheck.IsChecked == true);
        else if (ReferenceEquals(sender, ClipboardCheck)) _viewModel.SetModuleEnabled(NotchModuleID.Clipboard, ClipboardCheck.IsChecked == true);
        else if (ReferenceEquals(sender, TimerCheck)) _viewModel.SetModuleEnabled(NotchModuleID.Timer, TimerCheck.IsChecked == true);
        else if (ReferenceEquals(sender, SystemCheck)) _viewModel.SetModuleEnabled(NotchModuleID.System, SystemCheck.IsChecked == true);

        // Si era el último módulo activo, mantenerlo marcado.
        _initializing = true;
        LoadValues();
        _initializing = false;
    }

    private void OnScreenModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        _viewModel.ScreenDisplayMode = ScreenModeCombo.SelectedIndex == 1
            ? ScreenDisplayMode.AllScreens
            : ScreenDisplayMode.PrimaryScreen;
    }

    private void OnHoverDelayChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing) return;
        _viewModel.HoverDelay = HoverDelaySlider.Value;
        HoverDelayLabel.Text = $"{_viewModel.HoverDelay:0.00} s";
    }

    private void OnLaunchAtLoginChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _viewModel.LaunchAtLogin = LaunchAtLoginCheck.IsChecked == true;
    }

    private void OnNotificationsChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        NotificationManager.Shared.IsSystemNotificationsEnabled = NotificationsCheck.IsChecked == true;
    }
}
