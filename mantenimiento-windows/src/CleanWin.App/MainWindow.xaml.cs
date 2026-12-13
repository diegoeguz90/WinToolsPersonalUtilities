using System.Windows;
using System.Windows.Controls;
using CleanWin.App.Helpers;
using CleanWin.App.ViewModels;

namespace CleanWin.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Windows11ThemeHelper.ApplyWindowBackdrop(this);
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && Enum.TryParse<SidebarSection>(tag, out var section))
        {
            _viewModel.SelectedSection = section;
        }
    }

    private void GoToResults_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SelectedSection = SidebarSection.Results;
    }
}
