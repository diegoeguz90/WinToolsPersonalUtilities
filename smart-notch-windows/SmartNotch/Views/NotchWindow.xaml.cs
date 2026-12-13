using System.ComponentModel;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SmartNotch.Core;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;

namespace SmartNotch.Views;

internal sealed record ModuleTabItem(
    NotchModuleID Id,
    string Title,
    string Glyph,
    Brush TabBackground,
    Brush TabBorder,
    Brush Foreground);

public partial class NotchWindow : Window
{
    private readonly NotchViewModel _viewModel;
    private readonly NotchMetrics _metrics;
    private readonly Screen _screen;
    private readonly DispatcherTimer _hoverOpenTimer;
    private readonly DispatcherTimer _hoverCloseTimer;
    private bool _isClosing;

    private static readonly Brush ActiveTabBg = new SolidColorBrush(Color.FromArgb(44, 255, 255, 255));
    private static readonly Brush InactiveTabBg = Brushes.Transparent;
    private static readonly Brush ActiveTabBorder = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255));
    private static readonly Brush InactiveTabBorder = Brushes.Transparent;
    private static readonly Brush ActiveTabFg = Brushes.White;
    private static readonly Brush InactiveTabFg = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255));

    private static readonly Brush CollapsedBg = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0));
    private static readonly Brush ExpandedGlassBg = new SolidColorBrush(Color.FromArgb(228, 12, 12, 16));
    private static readonly Brush NormalBorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
    private static readonly Brush DragBorderBrush = new SolidColorBrush(Color.FromArgb(210, 96, 165, 250));

    public NotchWindow(NotchViewModel viewModel, NotchMetrics metrics, Screen screen)
    {
        InitializeComponent();

        _viewModel = viewModel;
        _metrics = metrics;
        _screen = screen;

        _hoverOpenTimer = new DispatcherTimer();
        _hoverOpenTimer.Tick += (_, _) =>
        {
            _hoverOpenTimer.Stop();
            if (_viewModel.IsHovering && !_viewModel.IsExpanded)
            {
                _viewModel.SetExpanded(true);
            }
        };

        _hoverCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _hoverCloseTimer.Tick += (_, _) =>
        {
            _hoverCloseTimer.Stop();
            _viewModel.CollapseIfUnpinned();
        };

        MediaView.Bind(_viewModel.MusicController);
        ShelfModuleView.Bind(_viewModel.ShelfManager);
        ClipboardModuleView.Bind(_viewModel.ClipboardManager);
        TimerModuleView.Bind(_viewModel.TimerManager);
        SystemModuleView.Bind(_viewModel.SystemMonitor);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.MusicController.PropertyChanged += (_, _) => UpdateCollapsedWings();
        _viewModel.TimerManager.PropertyChanged += (_, _) => UpdateCollapsedWings();
        _viewModel.ShelfManager.PropertyChanged += (_, _) => UpdateCollapsedWings();
        _viewModel.SystemMonitor.PropertyChanged += (_, _) => UpdateCollapsedWings();

        SourceInitialized += OnSourceInitialized;
        RefreshAllUi();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        IntPtr exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        long newStyle = exStyle.ToInt64() | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(newStyle));
        NativeMethods.SetWindowPos(
            hwnd,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _isClosing = true;
        _hoverOpenTimer.Stop();
        _hoverCloseTimer.Stop();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosing(e);
    }

    public void UpdateGeometry()
    {
        if (_isClosing) return;

        double scale = NativeMethods.GetMonitorScaleFactor(_screen.Bounds);
        var rect = _metrics.WindowRectForScreen(
            _screen.Bounds,
            scale,
            _viewModel.IsExpanded,
            _viewModel.HasActiveWings);

        Left = rect.X;
        Top = rect.Y;
        Width = rect.Width;
        Height = rect.Height;

        AnimateIslandDimensions();
    }

    private void AnimateIslandDimensions()
    {
        var targetSize = _viewModel.IsExpanded
            ? _metrics.ExpandedSize
            : _metrics.CollapsedContentSize(_viewModel.HasActiveWings);

        double targetRadius = _viewModel.IsExpanded ? 24 : 16;
        var duration = TimeSpan.FromMilliseconds(260);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };

        IslandBorder.BeginAnimation(WidthProperty, new DoubleAnimation(targetSize.Width, duration) { EasingFunction = easing });
        IslandBorder.BeginAnimation(HeightProperty, new DoubleAnimation(targetSize.Height, duration) { EasingFunction = easing });
        IslandBorder.CornerRadius = new CornerRadius(targetRadius);
        IslandBorder.Background = _viewModel.IsExpanded ? ExpandedGlassBg : CollapsedBg;
        IslandBorder.BorderBrush = _viewModel.IsDragTargeted ? DragBorderBrush : NormalBorderBrush;
        IslandBorder.BorderThickness = new Thickness(_viewModel.IsDragTargeted ? 1.5 : 1);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isClosing) return;

        switch (e.PropertyName)
        {
            case nameof(NotchViewModel.IsExpanded):
            case nameof(NotchViewModel.ActiveModule):
            case nameof(NotchViewModel.VisibleModules):
            case nameof(NotchViewModel.IsPinned):
                RefreshAllUi();
                break;
            case nameof(NotchViewModel.HasActiveWings):
                UpdateCollapsedWings();
                AnimateIslandDimensions();
                break;
            case nameof(NotchViewModel.IsDragTargeted):
                IslandBorder.BorderBrush = _viewModel.IsDragTargeted ? DragBorderBrush : NormalBorderBrush;
                IslandBorder.BorderThickness = new Thickness(_viewModel.IsDragTargeted ? 1.5 : 1);
                break;
        }
    }

    private void RefreshAllUi()
    {
        CollapsedPanel.Visibility = _viewModel.IsExpanded ? Visibility.Collapsed : Visibility.Visible;
        ExpandedPanel.Visibility = _viewModel.IsExpanded ? Visibility.Visible : Visibility.Collapsed;

        PinGlyph.Foreground = _viewModel.IsPinned
            ? new SolidColorBrush(Color.FromRgb(96, 165, 250))
            : new SolidColorBrush(Color.FromArgb(180, 255, 255, 255));

        var tabs = _viewModel.VisibleModules.Select(m =>
        {
            bool active = m == _viewModel.ActiveModule;
            return new ModuleTabItem(
                m,
                m.GetTitle(),
                m.GetGlyph(),
                active ? ActiveTabBg : InactiveTabBg,
                active ? ActiveTabBorder : InactiveTabBorder,
                active ? ActiveTabFg : InactiveTabFg);
        }).ToList();
        ModuleTabsControl.ItemsSource = tabs;

        MediaView.Visibility = _viewModel.ActiveModule == NotchModuleID.Music ? Visibility.Visible : Visibility.Collapsed;
        ShelfModuleView.Visibility = _viewModel.ActiveModule == NotchModuleID.Shelf ? Visibility.Visible : Visibility.Collapsed;
        ClipboardModuleView.Visibility = _viewModel.ActiveModule == NotchModuleID.Clipboard ? Visibility.Visible : Visibility.Collapsed;
        TimerModuleView.Visibility = _viewModel.ActiveModule == NotchModuleID.Timer ? Visibility.Visible : Visibility.Collapsed;
        SystemModuleView.Visibility = _viewModel.ActiveModule == NotchModuleID.System ? Visibility.Visible : Visibility.Collapsed;

        UpdateCollapsedWings();
        UpdateGeometry();
    }

    private void UpdateCollapsedWings()
    {
        if (_viewModel.IsExpanded) return;

        bool hasMusic = _viewModel.IsModuleEnabled(NotchModuleID.Music) && _viewModel.MusicController.HasTrack;
        bool hasTimer = _viewModel.IsModuleEnabled(NotchModuleID.Timer) && (_viewModel.TimerManager.IsRunning || _viewModel.TimerManager.IsFinished);
        bool hasShelf = _viewModel.IsModuleEnabled(NotchModuleID.Shelf) && _viewModel.ShelfManager.HasItems;
        bool hasAlert = _viewModel.IsModuleEnabled(NotchModuleID.System) && _viewModel.SystemMonitor.HasActiveAlert;

        // Ala izquierda
        if (hasMusic && _viewModel.MusicController.AlbumArt != null)
        {
            LeftAlbumThumb.Source = _viewModel.MusicController.AlbumArt;
            LeftAlbumThumbBorder.Visibility = Visibility.Visible;
            LeftWingGlyph.Visibility = Visibility.Collapsed;
        }
        else if (hasMusic)
        {
            LeftAlbumThumbBorder.Visibility = Visibility.Collapsed;
            LeftWingGlyph.Text = "\uE8D6";
            LeftWingGlyph.Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250));
            LeftWingGlyph.Visibility = Visibility.Visible;
        }
        else if (hasShelf)
        {
            LeftAlbumThumbBorder.Visibility = Visibility.Collapsed;
            LeftWingGlyph.Text = "\uE8B7";
            LeftWingGlyph.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
            LeftWingGlyph.Visibility = Visibility.Visible;
        }
        else
        {
            LeftAlbumThumbBorder.Visibility = Visibility.Collapsed;
            LeftWingGlyph.Visibility = Visibility.Collapsed;
        }

        // Centro
        if (hasMusic)
        {
            CollapsedCenterLabel.Text = _viewModel.MusicController.TrackTitle;
            CollapsedCenterLabel.Foreground = new SolidColorBrush(Color.FromArgb(225, 255, 255, 255));
        }
        else
        {
            CollapsedCenterLabel.Text = "SmartNotch";
            CollapsedCenterLabel.Foreground = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255));
        }

        // Ala derecha
        if (hasTimer)
        {
            RightWingLabel.Text = _viewModel.TimerManager.ShortLabel;
            RightWingLabel.Foreground = _viewModel.TimerManager.IsFinished
                ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
                : new SolidColorBrush(Color.FromRgb(52, 211, 153));
        }
        else if (hasAlert && _viewModel.SystemMonitor.ActiveAlert != null)
        {
            RightWingLabel.Text = _viewModel.SystemMonitor.ActiveAlert.FormattedValue;
            RightWingLabel.Foreground = new SolidColorBrush(Color.FromRgb(251, 146, 60));
        }
        else if (hasShelf)
        {
            RightWingLabel.Text = $"{_viewModel.ShelfManager.Items.Count}";
            RightWingLabel.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
        }
        else
        {
            RightWingLabel.Text = string.Empty;
        }
    }

    private void OnWindowMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _hoverCloseTimer.Stop();
        _viewModel.IsHovering = true;

        if (!_viewModel.IsExpanded)
        {
            _hoverOpenTimer.Interval = TimeSpan.FromSeconds(_viewModel.HoverDelay);
            _hoverOpenTimer.Start();
        }
    }

    private void OnWindowMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _hoverOpenTimer.Stop();
        _viewModel.IsHovering = false;
        _hoverCloseTimer.Start();
    }

    private void OnIslandMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_viewModel.IsExpanded)
        {
            _viewModel.TogglePin();
        }
    }

    private void OnModuleTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is NotchModuleID moduleId)
        {
            _viewModel.ActiveModule = moduleId;
        }
    }

    private void OnPinButtonClick(object sender, RoutedEventArgs e)
    {
        _viewModel.TogglePin();
    }

    private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
    {
        (System.Windows.Application.Current as App)?.OpenSettings();
    }

    private void OnWindowDragEnter(object sender, DragEventArgs e)
    {
        if (SmartNotch.Managers.ShelfManager.CanAcceptDrop(e.Data))
        {
            e.Effects = DragDropEffects.Copy;
            _viewModel.IsDragTargeted = true;
            if (_viewModel.IsModuleEnabled(NotchModuleID.Shelf))
            {
                _viewModel.ActiveModule = NotchModuleID.Shelf;
                _viewModel.SetExpanded(true);
            }
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = SmartNotch.Managers.ShelfManager.CanAcceptDrop(e.Data)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnWindowDragLeave(object sender, DragEventArgs e)
    {
        _viewModel.IsDragTargeted = false;
        _hoverCloseTimer.Start();
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        _viewModel.IsDragTargeted = false;
        e.Handled = true;

        if (_viewModel.IsModuleEnabled(NotchModuleID.Shelf))
        {
            _viewModel.ActiveModule = NotchModuleID.Shelf;
            _viewModel.SetExpanded(true);
        }

        await _viewModel.ShelfManager.AddFromDataObjectAsync(e.Data);
    }
}
