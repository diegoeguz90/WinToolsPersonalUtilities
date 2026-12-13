using System.Windows.Forms;
using Microsoft.Win32;
using SmartNotch.Views;

namespace SmartNotch.Core;

/// <summary>
/// Administra las ventanas flotantes de la Isla Dinámica en uno o múltiples monitores
/// y responde a cambios de resolución/pantallas en Windows 11.
/// </summary>
public sealed class NotchWindowController : IDisposable
{
    private readonly NotchViewModel _viewModel;
    private readonly List<NotchWindow> _windows = [];
    private readonly NotchMetrics _metrics = NotchMetrics.Measure();
    private bool _disposed;

    public NotchWindowController(NotchViewModel viewModel)
    {
        _viewModel = viewModel;
        _viewModel.ScreenModeChanged += RebuildWindows;
        _viewModel.ExpansionChanged += _ => RepositionAll();
        _viewModel.WingsChanged += RepositionAll;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    public void Start()
    {
        RebuildWindows();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(RebuildWindows);
    }

    public void RebuildWindows()
    {
        CloseAllWindows();

        var screens = ResolveTargetScreens();
        foreach (Screen screen in screens)
        {
            var win = new NotchWindow(_viewModel, _metrics, screen);
            _windows.Add(win);
            win.Show();
            win.UpdateGeometry();
        }
    }

    public void RepositionAll()
    {
        foreach (var win in _windows)
        {
            win.UpdateGeometry();
        }
    }

    private IReadOnlyList<Screen> ResolveTargetScreens()
    {
        var all = Screen.AllScreens;
        if (all.Length == 0) return [];

        return _viewModel.ScreenDisplayMode switch
        {
            ScreenDisplayMode.AllScreens => all,
            _ => [Screen.PrimaryScreen ?? all[0]]
        };
    }

    private void CloseAllWindows()
    {
        foreach (var win in _windows)
        {
            win.Close();
        }
        _windows.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        CloseAllWindows();
    }
}
