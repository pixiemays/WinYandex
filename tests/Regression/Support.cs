using YMusic.WinUI.Models;
using YMusic.WinUI.Services.Interfaces;

// Headless replacements for WinUI types. All callbacks execute on the test thread.
namespace Windows.UI.Text { public struct FontWeight { } }
namespace Microsoft.UI.Text
{
    public static class FontWeights
    {
        public static Windows.UI.Text.FontWeight ExtraBold => default;
        public static Windows.UI.Text.FontWeight SemiBold => default;
    }
}

namespace Microsoft.UI.Dispatching
{
    public sealed class DispatcherQueueTimer
    {
        public TimeSpan Interval { get; set; }
        public event EventHandler? Tick { add { } remove { } }
        public void Start() { }
        public void Stop() { }
    }

    public sealed class DispatcherQueue
    {
        public DispatcherQueueTimer CreateTimer() => new();
        public bool HasThreadAccess => true;
        public bool TryEnqueue(Action callback) { callback(); return true; }
        public static DispatcherQueue GetForCurrentThread() => new();
    }

    public sealed class DispatcherQueueController
    {
        public DispatcherQueue DispatcherQueue { get; } = new();
        public static DispatcherQueueController CreateOnCurrentThread() => new();
    }
}

namespace YMusic.WinUI
{
    internal static class App
    {
        internal static IServiceProvider? Services => null;
        internal static ILocalizationService Loc => new Localization();
        internal static Microsoft.UI.Dispatching.DispatcherQueue MainDispatcherQueue { get; } = new();
    }

    internal sealed class Localization : ILocalizationService
    {
        public string CurrentLanguage { get; set; } = "ru";
        public string this[string key] => key;
        public string GetString(string key) => key;
        public string GetString(string key, params object[] args) => key;
        public event EventHandler<string>? LanguageChanged { add { } remove { } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
    }
}

namespace YMusic.WinUI.Services.Interfaces
{
    internal sealed class DummySync : ITrackPlaybackCoordinator
    {
        public void Register(IEnumerable<Track> tracks) { }
        public void Unregister(IEnumerable<Track> tracks) { }
        public void Sync(IEnumerable<Track>? tracks = null) { }
    }

    public interface INavigationService
    {
        Task NavigateToArtistAsync(Artist artist);
        Task NavigateToAlbumAsync(Album album);
        Task NavigateToPlaylistAsync(Playlist playlist);
    }

    public interface IAudioPlayerService
    {
        void StopAndClear();
        Task PlayTrackAsync(Track track, List<Track> queue) => Task.CompletedTask;
        Track? CurrentTrack => null;
        bool IsPlaying => false;
        void Pause() { }
        void Play() { }
        PlaybackMode CurrentPlaybackMode { get => PlaybackMode.None; set { } }
        event EventHandler<Track?>? CurrentTrackChanged { add { } remove { } }
        Task PlayQueueAsync(IEnumerable<Track> tracks, int index) => Task.CompletedTask;
        Task ShuffleQueueAsync(IEnumerable<Track> tracks) => Task.CompletedTask;
    }

    internal sealed class DummyPlayer : IAudioPlayerService
    {
        public void StopAndClear() { }
    }

    internal sealed class MemoryAccount : ICredentialStorageService
    {
        public string? Marker;
        public string? UserId;
        public string? GetToken() => Marker;
        public bool HasToken() => Marker != null;
        public string? GetUserId() => HasToken() ? UserId ?? "42" : null;
        public void RemoveToken() { Marker = null; UserId = null; }
        public void SaveToken(string value, string? userId = null) { Marker = value; UserId = userId; }
        public void SaveUserId(string userId) => UserId = userId;
    }
}
