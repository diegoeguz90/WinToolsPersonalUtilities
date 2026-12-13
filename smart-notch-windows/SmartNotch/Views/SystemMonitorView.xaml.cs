using System.Windows;
using System.Windows.Media;
using SmartNotch.Managers;
using Point = System.Windows.Point;

namespace SmartNotch.Views;

public partial class SystemMonitorView : System.Windows.Controls.UserControl
{
    private SystemMonitorManager? _manager;

    public SystemMonitorView()
    {
        InitializeComponent();
    }

    public void Bind(SystemMonitorManager manager)
    {
        _manager = manager;
        _manager.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        if (_manager == null) return;

        CpuPercentText.Text = $"{_manager.CpuUsage:0}%";
        UpdateSparkline(_manager.CpuHistory);

        RamPercentText.Text = $"{_manager.RamUsagePercent:0}%";
        RamProgressBar.Value = _manager.RamUsagePercent;
        RamDetailText.Text = $"{_manager.RamUsedGb:0.0} / {_manager.RamTotalGb:0.0} GB";

        SsdPercentText.Text = $"{_manager.SsdUsagePercent:0}%";
        SsdProgressBar.Value = _manager.SsdUsagePercent;
        SsdDetailText.Text = $"{_manager.SsdUsedGb:0} / {_manager.SsdTotalGb:0} GB";

        if (_manager.ActiveAlert != null)
        {
            AlertBanner.Visibility = Visibility.Visible;
            AlertText.Text = $"Alerta: {_manager.ActiveAlert.Title} ({_manager.ActiveAlert.FormattedValue})";
        }
        else
        {
            AlertBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateSparkline(double[] history)
    {
        const double width = 136;
        const double height = 38;
        var points = new PointCollection(history.Length);

        for (int i = 0; i < history.Length; i++)
        {
            double x = history.Length > 1 ? (i * width / (history.Length - 1)) : 0;
            double clamped = Math.Clamp(history[i], 0, 100);
            double y = height - (clamped / 100.0 * height);
            points.Add(new Point(x, y));
        }

        CpuSparkline.Points = points;
    }
}
