using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SmartNotch.Core;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace SmartNotch.Managers;

/// <summary>
/// Controlador universal de reproducción multimedia en Windows 11 mediante SMTC
/// (Spotify, Apple Music, navegadores, VLC, etc.).
/// </summary>
public sealed class MusicController : ObservableObject, IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _sessionManager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;
    private readonly DispatcherTimer _progressTimer;
    private bool _disposed;

    private string _trackTitle = string.Empty;
    private string _artistName = string.Empty;
    private string _albumTitle = string.Empty;
    private string _sourceAppName = string.Empty;
    private bool _isPlaying;
    private double _durationSeconds;
    private double _elapsedSeconds;
    private BitmapImage? _albumArt;
    private DateTime _lastTimelineSyncUtc = DateTime.UtcNow;

    public string TrackTitle
    {
        get => _trackTitle;
        private set
        {
            if (SetProperty(ref _trackTitle, value))
            {
                OnPropertyChanged(nameof(HasTrack));
            }
        }
    }

    public string ArtistName
    {
        get => _artistName;
        private set => SetProperty(ref _artistName, value);
    }

    public string AlbumTitle
    {
        get => _albumTitle;
        private set => SetProperty(ref _albumTitle, value);
    }

    public string SourceAppName
    {
        get => _sourceAppName;
        private set => SetProperty(ref _sourceAppName, value);
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        private set => SetProperty(ref _isPlaying, value);
    }

    public double DurationSeconds
    {
        get => _durationSeconds;
        private set
        {
            if (SetProperty(ref _durationSeconds, value))
            {
                OnPropertyChanged(nameof(ProgressFraction));
                OnPropertyChanged(nameof(DurationFormatted));
            }
        }
    }

    public double ElapsedSeconds
    {
        get => _elapsedSeconds;
        private set
        {
            if (SetProperty(ref _elapsedSeconds, value))
            {
                OnPropertyChanged(nameof(ProgressFraction));
                OnPropertyChanged(nameof(ElapsedFormatted));
            }
        }
    }

    public BitmapImage? AlbumArt
    {
        get => _albumArt;
        private set => SetProperty(ref _albumArt, value);
    }

    public bool HasTrack => !string.IsNullOrWhiteSpace(TrackTitle);

    public double ProgressFraction =>
        DurationSeconds > 0 ? Math.Clamp(ElapsedSeconds / DurationSeconds, 0.0, 1.0) : 0.0;

    public string ElapsedFormatted => FormatTime(ElapsedSeconds);
    public string DurationFormatted => FormatTime(DurationSeconds);

    public MusicController()
    {
        _progressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _progressTimer.Tick += OnProgressTick;
    }

    public async Task StartAsync()
    {
        try
        {
            _sessionManager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _sessionManager.CurrentSessionChanged += OnCurrentSessionChanged;
            AttachSession(_sessionManager.GetCurrentSession());
        }
        catch
        {
            // SMTC puede no estar disponible en entornos headless o de prueba.
        }
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        RunOnDispatcher(() => AttachSession(sender.GetCurrentSession()));
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_currentSession != null)
        {
            _currentSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _currentSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _currentSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }

        _currentSession = session;

        if (_currentSession == null)
        {
            ClearState();
            return;
        }

        _currentSession.MediaPropertiesChanged += OnMediaPropertiesChanged;
        _currentSession.PlaybackInfoChanged += OnPlaybackInfoChanged;
        _currentSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;

        SourceAppName = FormatAppName(_currentSession.SourceAppUserModelId);
        UpdatePlaybackInfo(_currentSession.GetPlaybackInfo());
        UpdateTimeline(_currentSession.GetTimelineProperties());
        _ = UpdateMediaPropertiesAsync(_currentSession);
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args)
    {
        RunOnDispatcher(() => _ = UpdateMediaPropertiesAsync(sender));
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        RunOnDispatcher(() => UpdatePlaybackInfo(sender.GetPlaybackInfo()));
    }

    private void OnTimelinePropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args)
    {
        RunOnDispatcher(() => UpdateTimeline(sender.GetTimelineProperties()));
    }

    private async Task UpdateMediaPropertiesAsync(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (props == null || session != _currentSession)
            {
                return;
            }

            TrackTitle = props.Title ?? string.Empty;
            ArtistName = props.Artist ?? string.Empty;
            AlbumTitle = props.AlbumTitle ?? string.Empty;

            if (props.Thumbnail != null)
            {
                var bitmap = await LoadThumbnailAsync(props.Thumbnail);
                if (session == _currentSession)
                {
                    AlbumArt = bitmap;
                }
            }
            else
            {
                AlbumArt = null;
            }
        }
        catch
        {
            // Ignorar errores transitorios de lectura de sesión multimedia.
        }
    }

    private void UpdatePlaybackInfo(GlobalSystemMediaTransportControlsSessionPlaybackInfo? info)
    {
        if (info == null)
        {
            IsPlaying = false;
            _progressTimer.Stop();
            return;
        }

        IsPlaying = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if (IsPlaying)
        {
            _lastTimelineSyncUtc = DateTime.UtcNow;
            if (!_progressTimer.IsEnabled)
            {
                _progressTimer.Start();
            }
        }
        else
        {
            _progressTimer.Stop();
        }
    }

    private void UpdateTimeline(GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline)
    {
        if (timeline == null)
        {
            return;
        }

        DurationSeconds = Math.Max(0, timeline.EndTime.TotalSeconds);
        ElapsedSeconds = Math.Clamp(timeline.Position.TotalSeconds, 0, Math.Max(DurationSeconds, timeline.Position.TotalSeconds));
        _lastTimelineSyncUtc = DateTime.UtcNow;
    }

    private void OnProgressTick(object? sender, EventArgs e)
    {
        if (!IsPlaying || DurationSeconds <= 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        double delta = (now - _lastTimelineSyncUtc).TotalSeconds;
        _lastTimelineSyncUtc = now;
        ElapsedSeconds = Math.Min(DurationSeconds, ElapsedSeconds + delta);
    }

    public async Task TogglePlayPauseAsync()
    {
        if (_currentSession == null) return;
        try
        {
            await _currentSession.TryTogglePlayPauseAsync();
        }
        catch
        {
        }
    }

    public async Task NextTrackAsync()
    {
        if (_currentSession == null) return;
        try
        {
            await _currentSession.TrySkipNextAsync();
        }
        catch
        {
        }
    }

    public async Task PreviousTrackAsync()
    {
        if (_currentSession == null) return;
        try
        {
            await _currentSession.TrySkipPreviousAsync();
        }
        catch
        {
        }
    }

    private void ClearState()
    {
        TrackTitle = string.Empty;
        ArtistName = string.Empty;
        AlbumTitle = string.Empty;
        SourceAppName = string.Empty;
        IsPlaying = false;
        DurationSeconds = 0;
        ElapsedSeconds = 0;
        AlbumArt = null;
        _progressTimer.Stop();
    }

    private static async Task<BitmapImage?> LoadThumbnailAsync(IRandomAccessStreamReference thumbRef)
    {
        try
        {
            using IRandomAccessStreamWithContentType stream = await thumbRef.OpenReadAsync();
            using var netStream = stream.AsStreamForRead();
            using var mem = new MemoryStream();
            await netStream.CopyToAsync(mem);
            mem.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 128;
            bitmap.StreamSource = mem;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static string FormatAppName(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return string.Empty;
        string cleaned = appId;
        int bangIndex = cleaned.IndexOf('!');
        if (bangIndex > 0) cleaned = cleaned[..bangIndex];
        if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^4];
        }
        int dotIndex = cleaned.LastIndexOf('.');
        if (dotIndex >= 0 && dotIndex < cleaned.Length - 1)
        {
            cleaned = cleaned[(dotIndex + 1)..];
        }
        return cleaned;
    }

    private static string FormatTime(double seconds)
    {
        if (seconds < 0 || double.IsNaN(seconds)) seconds = 0;
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.TotalHours >= 1
            ? ts.ToString(@"h\:mm\:ss")
            : ts.ToString(@"m\:ss");
    }

    private static void RunOnDispatcher(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _progressTimer.Stop();
        if (_sessionManager != null)
        {
            _sessionManager.CurrentSessionChanged -= OnCurrentSessionChanged;
        }
        if (_currentSession != null)
        {
            _currentSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _currentSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _currentSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }
    }
}
