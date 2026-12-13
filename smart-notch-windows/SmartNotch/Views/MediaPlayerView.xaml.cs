using System.Windows;
using System.Windows.Controls;
using SmartNotch.Managers;

namespace SmartNotch.Views;

public partial class MediaPlayerView : System.Windows.Controls.UserControl
{
    private MusicController? _controller;

    public MediaPlayerView()
    {
        InitializeComponent();
    }

    public void Bind(MusicController controller)
    {
        _controller = controller;
        _controller.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        if (_controller == null) return;

        bool hasTrack = _controller.HasTrack;
        EmptyState.Visibility = hasTrack ? Visibility.Collapsed : Visibility.Visible;
        ActiveState.Visibility = hasTrack ? Visibility.Visible : Visibility.Collapsed;

        if (!hasTrack) return;

        TrackTitleText.Text = _controller.TrackTitle;
        ArtistText.Text = string.IsNullOrWhiteSpace(_controller.ArtistName) ? "Artista desconocido" : _controller.ArtistName;
        SourceAppText.Text = _controller.SourceAppName;
        SourceAppBadge.Visibility = string.IsNullOrWhiteSpace(_controller.SourceAppName)
            ? Visibility.Collapsed
            : Visibility.Visible;

        AlbumArtImage.Source = _controller.AlbumArt;
        TrackProgressBar.Value = _controller.ProgressFraction;
        ElapsedText.Text = _controller.ElapsedFormatted;
        DurationText.Text = _controller.DurationFormatted;
        PlayPauseGlyph.Text = _controller.IsPlaying ? "\uE769" : "\uE768";
    }

    private async void OnPreviousClick(object sender, RoutedEventArgs e)
    {
        if (_controller != null) await _controller.PreviousTrackAsync();
    }

    private async void OnPlayPauseClick(object sender, RoutedEventArgs e)
    {
        if (_controller != null) await _controller.TogglePlayPauseAsync();
    }

    private async void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_controller != null) await _controller.NextTrackAsync();
    }
}
