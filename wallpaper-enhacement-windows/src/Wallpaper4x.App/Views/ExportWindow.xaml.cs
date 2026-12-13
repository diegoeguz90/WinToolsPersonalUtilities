using System.Collections.Generic;
using System.Windows;
using ComputeSharp;
using Wallpaper4x.Core.Engine;
using Wallpaper4x.Core.Models;

namespace Wallpaper4x.App.Views;

public partial class ExportWindow : Window
{
    private sealed record LabeledItem<T>(string Label, T Value);

    private readonly Rgba32[] _pixels;
    private readonly int _width;
    private readonly int _height;

    public ExportWindow(Rgba32[] pixels, int width, int height)
    {
        InitializeComponent();
        _pixels = pixels;
        _width = width;
        _height = height;

        ResolutionInfoText.Text = $"Output Resolution: {width} × {height} px";

        FormatCombo.ItemsSource = new List<LabeledItem<ExportFormat>>
        {
            new(ExportFormat.Png.DisplayName(), ExportFormat.Png),
            new(ExportFormat.Tiff.DisplayName(), ExportFormat.Tiff),
            new(ExportFormat.Jpeg.DisplayName(), ExportFormat.Jpeg),
            new(ExportFormat.Bmp.DisplayName(), ExportFormat.Bmp)
        };
        FormatCombo.SelectedValue = ExportFormat.Png;

        ColorSpaceCombo.ItemsSource = new List<LabeledItem<ColorSpaceOption>>
        {
            new(ColorSpaceOption.DisplayP3.DisplayName(), ColorSpaceOption.DisplayP3),
            new(ColorSpaceOption.SRgb.DisplayName(), ColorSpaceOption.SRgb)
        };
        ColorSpaceCombo.SelectedValue = ColorSpaceOption.DisplayP3;
    }

    private void OnSaveFileClick(object sender, RoutedEventArgs e)
    {
        var fmt = FormatCombo.SelectedValue is ExportFormat ef ? ef : ExportFormat.Png;
        var cs = ColorSpaceCombo.SelectedValue is ColorSpaceOption cso ? cso : ColorSpaceOption.DisplayP3;
        string ext = fmt.FileExtension();

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save Enhanced Wallpaper",
            Filter = $"{fmt.DisplayName()}|*.{ext}",
            FileName = $"Wallpaper4x_{_width}x{_height}.{ext}"
        };

        if (dlg.ShowDialog() == true)
        {
            FilterPipeline.SaveImage(_pixels, _width, _height, dlg.FileName, fmt, cs);
            System.Windows.MessageBox.Show($"Saved to:\n{dlg.FileName}", "Export Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }
    }

    private void OnSetWallpaperClick(object sender, RoutedEventArgs e)
    {
        bool ok = WallpaperProcessor.SetAsWallpaper(_pixels, _width, _height);
        if (ok)
        {
            System.Windows.MessageBox.Show("Windows desktop wallpaper updated!", "Wallpaper4x", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }
        else
        {
            System.Windows.MessageBox.Show("Failed to set desktop wallpaper.", "Wallpaper4x", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
