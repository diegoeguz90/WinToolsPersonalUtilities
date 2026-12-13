using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Wallpaper4x.Core.Models;

namespace Wallpaper4x.App.Controls;

public partial class ComparisonCanvas : System.Windows.Controls.UserControl
{
    private double _splitRatio = 0.5;
    private bool _isDraggingSplit;
    private bool _isPanning;
    private System.Windows.Point _panStart;
    private double _panOriginX;
    private double _panOriginY;
    private CancellationTokenSource? _toastCts;

    public bool IsEraserActive { get; private set; }
    public BokehMode ActiveBokehMode { get; set; } = BokehMode.Off;

    public event Action<string>? FileDropped;
    public event Action? OpenRequested;
    public event Action<float, float>? FocusPointChanged;

    public ComparisonCanvas()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateSplitVisuals();
        EraserInkCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = System.Windows.Media.Color.FromArgb(165, 239, 68, 68),
            Width = 24,
            Height = 24,
            FitToCurve = false
        };
    }

    public async void ShowToast(string message, bool isSuccess = true)
    {
        _toastCts?.Cancel();
        _toastCts = new CancellationTokenSource();
        var token = _toastCts.Token;

        ToastIcon.Text = isSuccess ? "✓" : "!";
        ToastIcon.Foreground = isSuccess
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11));
        ToastText.Text = message;
        ToastBanner.Visibility = Visibility.Visible;

        try
        {
            await Task.Delay(3200, token);
            ToastBanner.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void SetImages(BitmapSource? original, BitmapSource? processed, bool isLivePreview)
    {
        if (original is null)
        {
            EmptyStatePanel.Visibility = Visibility.Visible;
            ImageViewport.Visibility = Visibility.Collapsed;
            SplitOverlay.Visibility = Visibility.Collapsed;
            BeforeBadge.Visibility = Visibility.Collapsed;
            AfterBadge.Visibility = Visibility.Collapsed;
            LivePreviewBadge.Visibility = Visibility.Collapsed;
            ZoomBar.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyStatePanel.Visibility = Visibility.Collapsed;
        ImageViewport.Visibility = Visibility.Visible;
        ZoomBar.Visibility = Visibility.Visible;

        BeforeImage.Source = original;
        AfterImage.Source = processed ?? original;

        bool showSplit = processed is not null;
        SplitOverlay.Visibility = showSplit ? Visibility.Visible : Visibility.Collapsed;
        BeforeBadge.Visibility = showSplit ? Visibility.Visible : Visibility.Collapsed;
        AfterBadge.Visibility = showSplit ? Visibility.Visible : Visibility.Collapsed;
        AfterBadgeText.Text = isLivePreview ? "LIVE PREVIEW" : "ENHANCED";
        LivePreviewBadge.Visibility = isLivePreview ? Visibility.Visible : Visibility.Collapsed;
        UpdateSplitVisuals();
    }

    public void SetProcessing(bool isProcessing, double progress = 0, string status = "")
    {
        ProgressOverlay.Visibility = isProcessing ? Visibility.Visible : Visibility.Collapsed;
        ProgressBar.Value = Math.Clamp(progress * 100.0, 0, 100);
        ProgressStatusText.Text = status;
    }

    public void SetEraserMode(bool enabled, double brushSize)
    {
        IsEraserActive = enabled;
        EraserInkCanvas.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        EraserInkCanvas.EditingMode = enabled ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.None;
        EraserInkCanvas.DefaultDrawingAttributes.Width = brushSize;
        EraserInkCanvas.DefaultDrawingAttributes.Height = brushSize;
    }

    public void ClearEraserStrokes() => EraserInkCanvas.Strokes.Clear();

    public bool HasEraserStrokes => EraserInkCanvas.Strokes.Count > 0;

    public float[] BuildEraserMask(int imgW, int imgH)
    {
        var mask = new float[imgW * imgH];
        if (EraserInkCanvas.Strokes.Count == 0 || BeforeImage.ActualWidth <= 0 || BeforeImage.ActualHeight <= 0)
            return mask;

        double viewW = BeforeImage.ActualWidth;
        double viewH = BeforeImage.ActualHeight;
        double scaleX = imgW / viewW;
        double scaleY = imgH / viewH;

        foreach (var stroke in EraserInkCanvas.Strokes)
        {
            double radiusPx = (stroke.DrawingAttributes.Width * 0.5) * Math.Max(scaleX, scaleY);
            double rSq = radiusPx * radiusPx;
            var pts = stroke.StylusPoints;

            for (int i = 0; i < pts.Count; i++)
            {
                double cx = pts[i].X * scaleX;
                double cy = pts[i].Y * scaleY;
                StampCircle(mask, imgW, imgH, cx, cy, radiusPx, rSq);

                if (i > 0)
                {
                    double px = pts[i - 1].X * scaleX;
                    double py = pts[i - 1].Y * scaleY;
                    double dist = Math.Sqrt((cx - px) * (cx - px) + (cy - py) * (cy - py));
                    int steps = Math.Max(1, (int)(dist / Math.Max(1.0, radiusPx * 0.35)));
                    for (int s = 1; s < steps; s++)
                    {
                        double t = (double)s / steps;
                        StampCircle(mask, imgW, imgH, px + (cx - px) * t, py + (cy - py) * t, radiusPx, rSq);
                    }
                }
            }
        }

        return mask;
    }

    private static void StampCircle(float[] mask, int w, int h, double cx, double cy, double r, double rSq)
    {
        int x0 = Math.Max(0, (int)Math.Floor(cx - r));
        int x1 = Math.Min(w - 1, (int)Math.Ceiling(cx + r));
        int y0 = Math.Max(0, (int)Math.Floor(cy - r));
        int y1 = Math.Min(h - 1, (int)Math.Ceiling(cy + r));

        for (int y = y0; y <= y1; y++)
        {
            double dy = y - cy;
            for (int x = x0; x <= x1; x++)
            {
                double dx = x - cx;
                if (dx * dx + dy * dy <= rSq)
                    mask[y * w + x] = 1.0f;
            }
        }
    }

    private void UpdateSplitVisuals()
    {
        if (SplitOverlay.Visibility != Visibility.Visible || ActualWidth <= 0 || ActualHeight <= 0)
        {
            AfterImage.Clip = null;
            return;
        }

        double x = Math.Clamp(_splitRatio * ActualWidth, 0, ActualWidth);
        SplitLine.X1 = x;
        SplitLine.X2 = x;
        SplitLine.Y1 = 0;
        SplitLine.Y2 = ActualHeight;

        Canvas.SetLeft(SplitHandle, x - SplitHandle.Width / 2);
        Canvas.SetTop(SplitHandle, ActualHeight / 2 - SplitHandle.Height / 2);

        if (AfterImage.ActualWidth > 0 && AfterImage.ActualHeight > 0)
        {
            var topLeft = RootGrid.TranslatePoint(new System.Windows.Point(x, 0), AfterImage);
            double clipX = Math.Clamp(topLeft.X, 0, AfterImage.ActualWidth);
            AfterImage.Clip = new RectangleGeometry(new Rect(clipX, 0, Math.Max(0, AfterImage.ActualWidth - clipX), AfterImage.ActualHeight));
        }
    }

    private void OnFileDragOver(object sender, System.Windows.DragEventArgs e)
    {
        bool valid = e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop);
        e.Effects = valid ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
        DropHighlight.Visibility = valid ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnFileDragLeave(object sender, System.Windows.DragEventArgs e)
    {
        DropHighlight.Visibility = Visibility.Collapsed;
    }

    private void OnFileDrop(object sender, System.Windows.DragEventArgs e)
    {
        DropHighlight.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files && files.Length > 0)
            FileDropped?.Invoke(files[0]);
    }

    private void OnOpenClick(object sender, RoutedEventArgs e) => OpenRequested?.Invoke();

    private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (IsEraserActive || ImageViewport.Visibility != Visibility.Visible) return;

        var pos = e.GetPosition(RootGrid);
        double splitX = _splitRatio * ActualWidth;
        if (SplitOverlay.Visibility == Visibility.Visible && Math.Abs(pos.X - splitX) < 22)
        {
            _isDraggingSplit = true;
            RootGrid.CaptureMouse();
            return;
        }

        if (ActiveBokehMode is BokehMode.Radial or BokehMode.TiltShift && BeforeImage.ActualWidth > 0)
        {
            var imgPt = e.GetPosition(BeforeImage);
            float fx = Math.Clamp((float)(imgPt.X / BeforeImage.ActualWidth), 0f, 1f);
            float fy = Math.Clamp((float)(imgPt.Y / BeforeImage.ActualHeight), 0f, 1f);
            FocusPointChanged?.Invoke(fx, fy);
        }
    }

    private void OnCanvasMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_isDraggingSplit && ActualWidth > 0)
        {
            var pos = e.GetPosition(RootGrid);
            _splitRatio = Math.Clamp(pos.X / ActualWidth, 0.02, 0.98);
            UpdateSplitVisuals();
        }
        else if (_isPanning)
        {
            var pos = e.GetPosition(RootGrid);
            PanTransform.X = _panOriginX + (pos.X - _panStart.X);
            PanTransform.Y = _panOriginY + (pos.Y - _panStart.Y);
            UpdateSplitVisuals();
        }
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingSplit)
        {
            _isDraggingSplit = false;
            RootGrid.ReleaseMouseCapture();
        }
    }

    private void OnPanStart(object sender, MouseButtonEventArgs e)
    {
        if (ImageViewport.Visibility != Visibility.Visible) return;
        _isPanning = true;
        _panStart = e.GetPosition(RootGrid);
        _panOriginX = PanTransform.X;
        _panOriginY = PanTransform.Y;
        RootGrid.CaptureMouse();
    }

    private void OnPanEnd(object sender, MouseButtonEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            RootGrid.ReleaseMouseCapture();
        }
    }

    private void OnCanvasMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (ImageViewport.Visibility != Visibility.Visible) return;
        SetZoom(ZoomTransform.ScaleX * (e.Delta > 0 ? 1.12 : 0.89));
    }

    private void OnZoomInClick(object sender, RoutedEventArgs e) => SetZoom(ZoomTransform.ScaleX * 1.25);
    private void OnZoomOutClick(object sender, RoutedEventArgs e) => SetZoom(ZoomTransform.ScaleX * 0.8);

    private void SetZoom(double scale)
    {
        double nextScale = Math.Clamp(scale, 0.5, 12.0);
        ZoomTransform.ScaleX = nextScale;
        ZoomTransform.ScaleY = nextScale;
        ZoomPercentText.Text = $"{(int)Math.Round(nextScale * 100)}%";
        UpdateSplitVisuals();
    }

    private void OnResetZoomClick(object sender, RoutedEventArgs e)
    {
        PanTransform.X = 0.0;
        PanTransform.Y = 0.0;
        SetZoom(1.0);
    }
}
