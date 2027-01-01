#nullable enable

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using YMusic.WinUI.Helpers;
using YMusic.WinUI.Models;

namespace YMusic.WinUI.Views.Controls;

public sealed partial class TrackRowControl : UserControl
{
    public TrackRowControl()
    {
        InitializeComponent();
        Unloaded += (_, _) => Bindings.StopTracking();
    }

    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(Track), typeof(TrackRowControl), new PropertyMetadata(null));

    public Track? Item
    {
        get => (Track?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    // Layout is fixed by the owning template. Only Track changes during recycling.
    public bool LinkTitleAndAlbum { get; set; }
    public bool ShowPlainAlbum { get; set; }
    public bool LinkArtist { get; set; } = true;
    public bool ShowLike { get; set; } = true;
    public bool ShowUnavailableBadge { get; set; }
    public double TitleSpacing { get; set; }
    public double LikeSize { get; set; } = 34;

    private bool UsePlainTitle => !LinkTitleAndAlbum;
    private bool UsePlainArtist => !LinkArtist;
    private int TitleSpan => LinkTitleAndAlbum || ShowPlainAlbum ? 1 : 2;
    private GridLength ActionsWidth => new(ShowLike ? 80 : 34);
    private CornerRadius LikeRadius => new(LikeSize / 2);

    // Keep the original button as sender for the page's navigation and playback handlers.
    public event RoutedEventHandler? TitleClick;
    public event RoutedEventHandler? AlbumClick;
    public event RoutedEventHandler? LikeClick;

    private void TrackTitle_Click(object sender, RoutedEventArgs e) => TitleClick?.Invoke(sender, e);
    private void TrackAlbum_Click(object sender, RoutedEventArgs e) => AlbumClick?.Invoke(sender, e);
    private void LikeButton_Click(object sender, RoutedEventArgs e) => LikeClick?.Invoke(sender, e);

    private async void TrackArtist_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement anchor && Item is { } track)
            await ArtistNavigationHelper.NavigateToTrackArtistAsync(anchor, track);
    }
}
