using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WinToolsLauncher.Models;
using WinToolsLauncher.Services;

namespace WinToolsLauncher;

public partial class MainWindow : Window
{
    private readonly IReadOnlyList<ToolApp> _tools;
    private readonly DispatcherTimer _statusTimer;

    public MainWindow()
    {
        InitializeComponent();
        VersionBadgeText.Text = $"v{UpdateService.CurrentVersionString}";

        _tools = AppDiscoveryService.CreateCatalog();
        ToolsItemsControl.ItemsSource = _tools;
        RefreshToolsStatus();

        _statusTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _statusTimer.Tick += (_, _) => RefreshToolsStatus();
        _statusTimer.Start();
    }

    private void RefreshToolsStatus()
    {
        AppDiscoveryService.RefreshStatus(_tools);
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshToolsStatus();
        StatusMessageText.Text = "Estado actualizado.";
    }

    private void LaunchAppButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ToolApp tool })
        {
            if (AppDiscoveryService.Launch(tool, out var error))
            {
                StatusMessageText.Text = $"Iniciado {tool.Name}.";
            }
            else
            {
                StatusMessageText.Text = error ?? $"Error al iniciar {tool.Name}.";
                MessageBox.Show(StatusMessageText.Text, "WinTools Command Center", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void StopAppButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ToolApp tool })
        {
            AppDiscoveryService.Stop(tool);
            StatusMessageText.Text = $"Se envió señal de cierre a {tool.Name}.";
        }
    }

    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        StatusMessageText.Text = "Consultando GitHub Releases...";

        try
        {
            var result = await UpdateService.CheckForUpdatesAsync();
            if (!result.IsSuccess)
            {
                StatusMessageText.Text = $"Error al buscar actualizaciones: {result.ErrorMessage}";
                return;
            }

            if (!result.UpdateAvailable)
            {
                StatusMessageText.Text = result.ErrorMessage ?? $"Ya tienes la última versión (v{result.CurrentVersion}).";
                return;
            }

            if (string.IsNullOrWhiteSpace(result.InstallerDownloadUrl))
            {
                StatusMessageText.Text = $"Hay una nueva versión (v{result.LatestVersion}), pero sin instalador adjunto.";
                return;
            }

            var confirm = MessageBox.Show(
                $"Hay una nueva versión disponible: v{result.LatestVersion} (actual: v{result.CurrentVersion}).\n\n¿Deseas descargar e instalar la actualización ahora?",
                "Actualización disponible",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (confirm == MessageBoxResult.Yes)
            {
                StatusMessageText.Text = $"Descargando v{result.LatestVersion}...";
                await UpdateService.DownloadAndRunInstallerAsync(result.InstallerDownloadUrl);
                Application.Current.Shutdown();
            }
            else
            {
                StatusMessageText.Text = $"Actualización v{result.LatestVersion} pospuesta.";
            }
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void OpenInstallFolderButton_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = AppContext.BaseDirectory,
            UseShellExecute = true
        });
    }

    private void OpenGitHubButton_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://github.com/diegoeguz90/WinToolsPersonalUtilities",
            UseShellExecute = true
        });
    }
}
