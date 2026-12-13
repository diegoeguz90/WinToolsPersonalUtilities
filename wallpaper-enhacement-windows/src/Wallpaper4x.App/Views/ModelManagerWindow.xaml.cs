using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Wallpaper4x.Core.Models;

namespace Wallpaper4x.App.Views;

public partial class ModelManagerWindow : Window
{
    private CancellationTokenSource? _cts;

    public sealed class ModelRowViewModel
    {
        public required string Id { get; init; }
        public required string DisplayName { get; init; }
        public required string Subtitle { get; init; }
        public required string MetaText { get; init; }
        public required Visibility ActiveBadgeVisibility { get; init; }
        public required Visibility DownloadVisibility { get; init; }
        public required Visibility ActivateVisibility { get; init; }
        public required Visibility DeleteVisibility { get; init; }
    }

    public ModelManagerWindow()
    {
        InitializeComponent();
        RefreshList();
    }

    private void RefreshList()
    {
        var mgr = OnnxModelManager.Shared;
        mgr.RefreshInstalledModels();
        var rows = new List<ModelRowViewModel>();

        foreach (var item in AIModelDescriptor.Catalog)
        {
            bool installed = mgr.InstalledModelIds.Contains(item.Id);
            bool active = installed && item.Kind == ModelKind.SuperResolution &&
                          string.Equals(mgr.ActiveModelId, item.Id, StringComparison.OrdinalIgnoreCase);

            rows.Add(new ModelRowViewModel
            {
                Id = item.Id,
                DisplayName = item.DisplayName,
                Subtitle = item.Subtitle,
                MetaText = $"~{item.ApproxSizeMB} MB • {item.BestFor}",
                ActiveBadgeVisibility = active ? Visibility.Visible : Visibility.Collapsed,
                DownloadVisibility = installed ? Visibility.Collapsed : Visibility.Visible,
                ActivateVisibility = installed && !active && item.Kind == ModelKind.SuperResolution ? Visibility.Visible : Visibility.Collapsed,
                DeleteVisibility = installed ? Visibility.Visible : Visibility.Collapsed
            });
        }

        if (mgr.CustomModelPath is not null)
        {
            bool active = string.Equals(mgr.ActiveModelId, "custom", StringComparison.OrdinalIgnoreCase);
            rows.Add(new ModelRowViewModel
            {
                Id = "custom",
                DisplayName = "Custom ONNX Model",
                Subtitle = System.IO.Path.GetFileName(mgr.CustomModelPath),
                MetaText = mgr.CustomModelPath,
                ActiveBadgeVisibility = active ? Visibility.Visible : Visibility.Collapsed,
                DownloadVisibility = Visibility.Collapsed,
                ActivateVisibility = active ? Visibility.Collapsed : Visibility.Visible,
                DeleteVisibility = Visibility.Visible
            });
        }

        ModelsList.ItemsSource = rows;
    }

    private async void OnDownloadClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string id }) return;
        var descriptor = AIModelDescriptor.Catalog.FirstOrDefault(m => m.Id == id);
        if (descriptor is null) return;

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        DownloadProgressBar.Visibility = Visibility.Visible;
        DownloadProgressBar.Value = 2;

        try
        {
            var prog = new Progress<(double Progress, string Status)>(p =>
            {
                DownloadProgressBar.Value = p.Progress * 100.0;
                StatusLabel.Text = p.Status;
            });
            await OnnxModelManager.Shared.DownloadModelAsync(descriptor, prog, _cts.Token);
            RefreshList();
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Download failed: {ex.Message}";
        }
        finally
        {
            DownloadProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnActivateClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string id }) return;
        OnnxModelManager.Shared.ActiveModelId = id;
        StatusLabel.Text = $"Active AI model set to {id}.";
        RefreshList();
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string id }) return;
        OnnxModelManager.Shared.DeleteModel(id);
        StatusLabel.Text = $"Removed model {id}.";
        RefreshList();
    }

    private void OnImportCustomClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select ONNX Super-Resolution Model",
            Filter = "ONNX Models (*.onnx)|*.onnx"
        };
        if (dlg.ShowDialog() == true)
        {
            OnnxModelManager.Shared.ImportCustomModel(dlg.FileName);
            StatusLabel.Text = $"Imported custom model: {System.IO.Path.GetFileName(dlg.FileName)}";
            RefreshList();
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Close();
    }
}
