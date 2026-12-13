using System.Windows;
using System.Windows.Media;
using SmartNotch.Managers;
using Color = System.Windows.Media.Color;

namespace SmartNotch.Views;

public partial class TimerView : System.Windows.Controls.UserControl
{
    private TimerManager? _manager;

    public TimerView()
    {
        InitializeComponent();
    }

    public void Bind(TimerManager manager)
    {
        _manager = manager;
        _manager.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        if (_manager == null) return;

        CountdownText.Text = _manager.FormattedRemaining;
        TimerProgressBar.Value = _manager.ProgressFraction;

        if (_manager.IsFinished)
        {
            CountdownText.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            TimerProgressBar.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            StatusText.Text = "¡Tiempo completado!";
            PauseResumeButton.Visibility = Visibility.Collapsed;
            ResetButton.Visibility = Visibility.Visible;
        }
        else if (_manager.IsRunning)
        {
            CountdownText.Foreground = System.Windows.Media.Brushes.White;
            TimerProgressBar.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            StatusText.Text = "En curso...";
            PauseResumeButton.Content = "Pausar";
            PauseResumeButton.Visibility = Visibility.Visible;
            ResetButton.Visibility = Visibility.Visible;
        }
        else if (_manager.RemainingSeconds > 0)
        {
            CountdownText.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
            TimerProgressBar.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
            StatusText.Text = "En pausa";
            PauseResumeButton.Content = "Reanudar";
            PauseResumeButton.Visibility = Visibility.Visible;
            ResetButton.Visibility = Visibility.Visible;
        }
        else
        {
            CountdownText.Foreground = System.Windows.Media.Brushes.White;
            TimerProgressBar.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            StatusText.Text = "Elige un preset para iniciar";
            PauseResumeButton.Visibility = Visibility.Collapsed;
            ResetButton.Visibility = Visibility.Collapsed;
        }
    }

    private void OnPresetClick(object sender, RoutedEventArgs e)
    {
        if (_manager != null && sender is FrameworkElement fe && int.TryParse(fe.Tag?.ToString(), out int minutes))
        {
            _manager.StartMinutes(minutes);
        }
    }

    private void OnPauseResumeClick(object sender, RoutedEventArgs e)
    {
        _manager?.TogglePause();
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        _manager?.Reset();
    }
}
