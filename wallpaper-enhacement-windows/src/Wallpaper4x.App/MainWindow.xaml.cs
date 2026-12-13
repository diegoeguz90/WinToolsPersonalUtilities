using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ComputeSharp;
using Wallpaper4x.App.Views;
using Wallpaper4x.Core.Engine;
using Wallpaper4x.Core.Models;

namespace Wallpaper4x.App;

public partial class MainWindow : Window
{
    private sealed record LabeledItem<T>(string Label, T Value);

    private readonly WallpaperProcessor _processor = new();
    private readonly FilterSettings _filters = new();
    private readonly List<DisplayTarget> _targets;
    private readonly Stack<(Rgba32[] Pixels, int Width, int Height)> _eraserUndo = new();

    private Rgba32[]? _sourcePixels;
    private int _srcW;
    private int _srcH;
    private BitmapSource? _originalBitmap;

    private Rgba32[]? _processedPixels;
    private int _procW;
    private int _procH;

    private CancellationTokenSource? _processCts;
    private CancellationTokenSource? _previewCts;
    private UpscaleFactor _selectedScale = UpscaleFactor.X4;
    private bool _isInitialized;

    public MainWindow()
    {
        InitializeComponent();

        var hw = HardwareCapabilities.Current();
        GpuTelemetryText.Text = $"{hw.GpuName} • {hw.DedicatedVideoMemoryMB} MB VRAM • DirectX 12 + DirectML";

        _targets = DisplayTarget.DetectTargets();
        TargetCombo.ItemsSource = _targets;
        TargetCombo.SelectedIndex = 0;

        EngineCombo.ItemsSource = new List<LabeledItem<UpscaleEngineMode>>
        {
            new(UpscaleEngineMode.AiDirectML.DisplayName(), UpscaleEngineMode.AiDirectML),
            new(UpscaleEngineMode.DirectX12Gpu.DisplayName(), UpscaleEngineMode.DirectX12Gpu)
        };
        RefreshModelBadgeAndEngine();

        DenoiseCombo.ItemsSource = new List<LabeledItem<DenoiseLevel>>
        {
            new("Off", DenoiseLevel.None),
            new("Low (Recommended)", DenoiseLevel.Low),
            new("Medium", DenoiseLevel.Medium),
            new("High", DenoiseLevel.High)
        };
        DenoiseCombo.SelectedValue = DenoiseLevel.Low;

        BokehCombo.ItemsSource = new List<LabeledItem<BokehMode>>
        {
            new(BokehMode.Off.DisplayName(), BokehMode.Off),
            new(BokehMode.AiSubject.DisplayName(), BokehMode.AiSubject),
            new(BokehMode.Radial.DisplayName(), BokehMode.Radial),
            new(BokehMode.TiltShift.DisplayName(), BokehMode.TiltShift)
        };
        BokehCombo.SelectedValue = BokehMode.Off;

        FitCombo.ItemsSource = new List<LabeledItem<WallpaperFitMode>>
        {
            new(WallpaperFitMode.FillCrop.DisplayName(), WallpaperFitMode.FillCrop),
            new(WallpaperFitMode.BokehAmbientPad.DisplayName(), WallpaperFitMode.BokehAmbientPad),
            new(WallpaperFitMode.FitContain.DisplayName(), WallpaperFitMode.FitContain),
            new(WallpaperFitMode.OriginalScaled.DisplayName(), WallpaperFitMode.OriginalScaled)
        };
        FitCombo.SelectedValue = WallpaperFitMode.FillCrop;

        Canvas.FileDropped += LoadImageFromPath;
        Canvas.OpenRequested += () => OnOpenClick(this, new RoutedEventArgs());
        Canvas.FocusPointChanged += (fx, fy) =>
        {
            _filters.FocusPointX = fx;
            _filters.FocusPointY = fy;
            ScheduleLivePreview();
        };

        _isInitialized = true;
    }

    private void RefreshModelBadgeAndEngine()
    {
        bool hasAi = OnnxModelManager.Shared.GetActiveSuperResModelPath() is not null;
        ModelStatusBadge.Text = hasAi ? $"AI: {OnnxModelManager.Shared.ActiveModelId}" : "DX12 Ready (No AI Model)";
        EngineCombo.SelectedValue = hasAi ? UpscaleEngineMode.AiDirectML : UpscaleEngineMode.DirectX12Gpu;
    }

    private void OnWindowKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OnOpenClick(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && ExportBtn.IsEnabled)
        {
            OnExportClick(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && ProcessBtn.IsEnabled)
        {
            OnProcessClick(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open Wallpaper Image",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp;*.webp|All Files|*.*"
        };
        if (dlg.ShowDialog() == true)
            LoadImageFromPath(dlg.FileName);
    }

    private void LoadImageFromPath(string path)
    {
        try
        {
            var (pixels, w, h) = FilterPipeline.LoadImageRgba32(path);
            _sourcePixels = pixels;
            _srcW = w;
            _srcH = h;
            _processedPixels = null;
            _eraserUndo.Clear();
            Canvas.ClearEraserStrokes();

            _originalBitmap = FilterPipeline.ToBitmapSource(pixels, w, h);
            Canvas.SetImages(_originalBitmap, null, isLivePreview: false);

            ProcessBtn.IsEnabled = true;
            ExportBtn.IsEnabled = false;
            SetWallpaperQuickBtn.IsEnabled = false;
            StatsText.Text = $"• Source: {w}×{h}";

            ScheduleLivePreview();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Could not load image:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnModelsClick(object sender, RoutedEventArgs e)
    {
        var dlg = new ModelManagerWindow { Owner = this };
        dlg.ShowDialog();
        RefreshModelBadgeAndEngine();
    }

    private void OnPresetPhotoClick(object sender, RoutedEventArgs e)
    {
        ApplySliders(DenoiseLevel.Low, sharp: 0.65f, clarity: 0.25f, vibrance: 0.15f, contrast: 1.04f, warmth: 0.05f, vignette: 0.12f, grain: 0.02f, BokehMode.Off, 18f);
        Canvas.ShowToast("Applied Crisp Photo preset");
    }

    private void OnPresetAnimeClick(object sender, RoutedEventArgs e)
    {
        ApplySliders(DenoiseLevel.Medium, sharp: 0.85f, clarity: 0.15f, vibrance: 0.22f, contrast: 1.05f, warmth: 0.0f, vignette: 0.0f, grain: 0.01f, BokehMode.Off, 18f);
        Canvas.ShowToast("Applied Anime / Digital Art preset");
    }

    private void OnPresetBokehClick(object sender, RoutedEventArgs e)
    {
        ApplySliders(DenoiseLevel.Low, sharp: 0.55f, clarity: 0.20f, vibrance: 0.12f, contrast: 1.03f, warmth: 0.05f, vignette: 0.20f, grain: 0.0f, BokehMode.AiSubject, 22f);
        Canvas.ShowToast("Applied Portrait Bokeh preset");
    }

    private void OnPresetResetClick(object sender, RoutedEventArgs e)
    {
        ApplySliders(DenoiseLevel.Low, sharp: 0.55f, clarity: 0.20f, vibrance: 0.10f, contrast: 1.02f, warmth: 0.0f, vignette: 0.0f, grain: 0.0f, BokehMode.Off, 18f);
        Canvas.ShowToast("Filters reset to defaults");
    }

    private void ApplySliders(DenoiseLevel denoise, float sharp, float clarity, float vibrance, float contrast, float warmth, float vignette, float grain, BokehMode bokeh, float bokehRadius)
    {
        _isInitialized = false;
        DenoiseCombo.SelectedValue = denoise;
        SharpSlider.Value = sharp;
        ClaritySlider.Value = clarity;
        VibranceSlider.Value = vibrance;
        ContrastSlider.Value = contrast;
        WarmthSlider.Value = warmth;
        VignetteSlider.Value = vignette;
        GrainSlider.Value = grain;
        BokehCombo.SelectedValue = bokeh;
        BokehRadiusSlider.Value = bokehRadius;
        _isInitialized = true;

        SyncFiltersFromUI();
        ScheduleLivePreview();
    }

    private void OnScaleSegmentChanged(object sender, RoutedEventArgs e)
    {
        if (Scale1Btn?.IsChecked == true) _selectedScale = UpscaleFactor.X1;
        else if (Scale2Btn?.IsChecked == true) _selectedScale = UpscaleFactor.X2;
        else if (Scale3Btn?.IsChecked == true) _selectedScale = UpscaleFactor.X3;
        else _selectedScale = UpscaleFactor.X4;

        if (_isInitialized)
            ScheduleLivePreview();
    }

    private void OnEraserToggled(object sender, RoutedEventArgs e)
    {
        bool active = EraserToggle.IsChecked == true;
        EraserPanel.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetEraserMode(active, BrushSizeSlider?.Value ?? 24);
    }

    private void OnBrushSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isInitialized) return;
        BrushSizeVal.Text = $"{(int)e.NewValue} px";
        if (Canvas.IsEraserActive)
            Canvas.SetEraserMode(true, e.NewValue);
    }

    private async void OnApplyEraseClick(object sender, RoutedEventArgs e)
    {
        if (_sourcePixels is null || !Canvas.HasEraserStrokes) return;

        var mask = Canvas.BuildEraserMask(_srcW, _srcH);
        _eraserUndo.Push((_sourcePixels, _srcW, _srcH));

        Canvas.SetProcessing(true, 0.5, "Inpainting on DirectX 12 GPU...");
        try
        {
            var (pixels, w, h) = (_sourcePixels, _srcW, _srcH);
            var inpainted = await Task.Run(() =>
            {
                using var srcTex = DirectXImageEngine.Shared.UploadRgba32(pixels, w, h);
                using var outTex = DirectXInpainter.Shared.Inpaint(srcTex, mask, w, h);
                return DirectXImageEngine.Shared.DownloadRgba32(outTex);
            });

            _sourcePixels = inpainted;
            _originalBitmap = FilterPipeline.ToBitmapSource(inpainted, _srcW, _srcH);
            Canvas.ClearEraserStrokes();
            Canvas.SetImages(_originalBitmap, null, isLivePreview: false);
            ScheduleLivePreview();
            Canvas.ShowToast("Object erased on DirectX 12 GPU");
        }
        finally
        {
            Canvas.SetProcessing(false);
        }
    }

    private void OnUndoEraseClick(object sender, RoutedEventArgs e)
    {
        if (_eraserUndo.Count == 0) return;
        var prev = _eraserUndo.Pop();
        _sourcePixels = prev.Pixels;
        _srcW = prev.Width;
        _srcH = prev.Height;
        _originalBitmap = FilterPipeline.ToBitmapSource(_sourcePixels, _srcW, _srcH);
        Canvas.SetImages(_originalBitmap, null, isLivePreview: false);
        ScheduleLivePreview();
        Canvas.ShowToast("Reverted last erase");
    }

    private void OnClearEraseClick(object sender, RoutedEventArgs e) => Canvas.ClearEraserStrokes();

    private void OnSettingChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        ScheduleLivePreview();
    }

    private void OnFilterSliderChanged(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized) return;
        SyncFiltersFromUI();
        ScheduleLivePreview();
    }

    private void SyncFiltersFromUI()
    {
        _filters.Denoise = DenoiseCombo.SelectedValue is DenoiseLevel dl ? dl : DenoiseLevel.Low;
        _filters.Sharpness = (float)SharpSlider.Value;
        _filters.Clarity = (float)ClaritySlider.Value;
        _filters.Vibrance = (float)VibranceSlider.Value;
        _filters.Contrast = (float)ContrastSlider.Value;
        _filters.Warmth = (float)WarmthSlider.Value;
        _filters.Vignette = (float)VignetteSlider.Value;
        _filters.AntiBandingGrain = (float)GrainSlider.Value;

        _filters.BokehMode = BokehCombo.SelectedValue is BokehMode bm ? bm : BokehMode.Off;
        _filters.BokehRadius = (float)BokehRadiusSlider.Value;
        _filters.BokehRingAmount = (float)BokehRingSlider.Value;
        _filters.FocusRadius = (float)FocusRadiusSlider.Value;
        Canvas.ActiveBokehMode = _filters.BokehMode;

        SharpVal.Text = _filters.Sharpness.ToString("F2");
        ClarityVal.Text = _filters.Clarity.ToString("F2");
        VibranceVal.Text = _filters.Vibrance.ToString("F2");
        ContrastVal.Text = _filters.Contrast.ToString("F2");
        WarmthVal.Text = _filters.Warmth.ToString("F2");
        VignetteVal.Text = _filters.Vignette.ToString("F2");
        GrainVal.Text = _filters.AntiBandingGrain.ToString("F2");
        BokehRadiusVal.Text = ((int)_filters.BokehRadius).ToString();
        BokehRingVal.Text = _filters.BokehRingAmount.ToString("F2");
        FocusRadiusVal.Text = _filters.FocusRadius.ToString("F2");
    }

    private async void ScheduleLivePreview()
    {
        if (_sourcePixels is null || _originalBitmap is null) return;

        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;

        var target = (DisplayTarget)(TargetCombo.SelectedItem ?? _targets[0]);
        var fitMode = FitCombo.SelectedValue is WallpaperFitMode fm ? fm : WallpaperFitMode.FillCrop;
        var filtersCopy = _filters.Clone();
        var (pixels, w, h) = (_sourcePixels, _srcW, _srcH);

        try
        {
            await Task.Delay(110, token);
            var preview = await Task.Run(() =>
                _processor.RenderLivePreview(pixels, w, h, filtersCopy, target, fitMode), token);

            if (preview is not null && !token.IsCancellationRequested)
            {
                var bmp = FilterPipeline.ToBitmapSource(preview.Value.Pixels, preview.Value.Width, preview.Value.Height);
                Canvas.SetImages(_originalBitmap, bmp, isLivePreview: true);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async void OnProcessClick(object sender, RoutedEventArgs e)
    {
        if (_sourcePixels is null || _originalBitmap is null) return;

        SyncFiltersFromUI();
        var scale = _selectedScale;
        var engine = EngineCombo.SelectedValue is UpscaleEngineMode em ? em : UpscaleEngineMode.DirectX12Gpu;
        var target = (DisplayTarget)(TargetCombo.SelectedItem ?? _targets[0]);
        var fitMode = FitCombo.SelectedValue is WallpaperFitMode fm ? fm : WallpaperFitMode.FillCrop;
        string? onnxPath = OnnxModelManager.Shared.GetActiveSuperResModelPath();

        if (engine == UpscaleEngineMode.AiDirectML && onnxPath is null)
        {
            var res = System.Windows.MessageBox.Show(
                "No Real-ESRGAN ONNX model is downloaded yet.\nOpen AI Models manager now to download one?",
                "AI Model Required",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (res == MessageBoxResult.Yes)
                OnModelsClick(this, new RoutedEventArgs());
            return;
        }

        _processCts?.Cancel();
        _processCts = new CancellationTokenSource();
        ProcessBtn.IsEnabled = false;
        Canvas.SetProcessing(true, 0.05, "Starting GPU pipeline...");

        try
        {
            var result = await _processor.ProcessAsync(
                _sourcePixels,
                _srcW,
                _srcH,
                scale,
                engine,
                onnxPath,
                _filters.Clone(),
                target,
                fitMode,
                progress: (pct, msg) => Dispatcher.Invoke(() => Canvas.SetProcessing(true, pct, msg)),
                cancellationToken: _processCts.Token);

            _processedPixels = result.Pixels;
            _procW = result.Width;
            _procH = result.Height;

            var bmp = FilterPipeline.ToBitmapSource(_processedPixels, _procW, _procH);
            Canvas.SetImages(_originalBitmap, bmp, isLivePreview: false);
            StatsText.Text = $"• Output: {_procW}×{_procH} ({result.ElapsedSeconds:F2}s • {result.EngineUsed})";
            ExportBtn.IsEnabled = true;
            SetWallpaperQuickBtn.IsEnabled = true;
            Canvas.ShowToast($"Enhanced to {_procW}×{_procH} in {result.ElapsedSeconds:F2}s");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Processing error:\n{ex.Message}", "Wallpaper4x", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Canvas.SetProcessing(false);
            ProcessBtn.IsEnabled = true;
        }
    }

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (_processedPixels is null) return;
        var dlg = new ExportWindow(_processedPixels, _procW, _procH) { Owner = this };
        dlg.ShowDialog();
    }

    private void OnQuickSetWallpaperClick(object sender, RoutedEventArgs e)
    {
        if (_processedPixels is null) return;
        bool ok = WallpaperProcessor.SetAsWallpaper(_processedPixels, _procW, _procH);
        Canvas.ShowToast(ok ? "Windows desktop wallpaper updated!" : "Failed to update wallpaper", isSuccess: ok);
    }
}
