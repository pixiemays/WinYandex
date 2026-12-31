using System.Net;
using YMusic.WinUI.Services.Implementations;
using YMusic.WinUI.Services.Interfaces;

internal static class LibraryRegression
{
    private const string Unavailable = "503";
    private const string Revision = """{"result":{"revision":9}}""";
    private const string Empty = """{"result":{"library":{"tracks":[]}}}""";
    private const string Liked = """{"result":{"tracks":[{"id":"10:1"}]}}""";
    private const string Playlist = """{"result":{"uid":42,"kind":3,"revision":8,"tracks":[]}}""";
    private const string Match = """
        {"result":{"tracks":{"results":[
          {"id":"11","title":"Other","artists":[{"name":"Someone"}],"durationMs":90000},
          {"id":"10","title":"Song","artists":[{"name":"Singer"}],"durationMs":180000}
        ]}}}
        """;

    internal static async Task RunAsync(Action<bool, string> check)
    {
        var api = new FakeApi();
        using var http = new HttpClient(api);
        using var service = new YandexMusicService(new MemoryAccount { Marker = "demo" }, http);
        var spotify = new SpotifyImportService(service);

        const string entries = """
            {"result":{"uid":42,"kind":3,"revision":8,"tracks":[
              {"id":"10"},{"id":"unresolved"},{"id":"10"}
            ]}}
            """;
        const string resolved = """{"result":[{"id":"10","title":"Song"}]}""";
        api.Respond(entries, resolved);
        var playlist = await service.GetPlaylistWithTracksAsync(42, 3);
        check(playlist?.ResolvedTracks.Count == 2 &&
              !ReferenceEquals(playlist.Tracks[0].Track, playlist.Tracks[2].Track),
            "Repeated unresolved IDs get distinct selectable objects and missing IDs keep their positions");

        api.Respond(entries, resolved);
        bool removed = await service.RemoveTrackFromPlaylistAsync(42, 3, 1, "10", 7);
        check(!removed && api.Count("/change-relative") == 0, "A stale revision makes no delete request");
        api.Respond(entries, resolved);
        removed = await service.RemoveTrackFromPlaylistAsync(42, 3, 1, "10", 8);
        check(!removed && api.Count("/change-relative") == 0, "A different ID at the same index blocks deletion");
        api.Respond("""{"result":{"tracks":[{"id":"10","track":{"id":"10"}}]}}""");
        removed = await service.RemoveTrackFromPlaylistAsync(42, 3, 0, "10", 1);
        check(!removed && api.Count("/change-relative") == 0, "A missing revision cannot be guessed");
        api.Respond(entries, resolved, Revision);
        removed = await service.RemoveTrackFromPlaylistAsync(42, 3, 2, "10", 8);
        check(removed && api.LastBody.Contains("revision=8") && api.LastBody.Contains("\"from\":2,\"to\":3"),
            "Removing the second duplicate uses the original index across an unresolved row");

        api.Respond(Unavailable, Liked);
        await service.EnsureDislikedTracksLoadedAsync();
        await service.EnsureDislikedTracksLoadedAsync();
        await service.EnsureDislikedTracksLoadedAsync();
        check(api.Count("/dislikes/tracks") == 2 && service.IsTrackDisliked("10"),
            "A failed dislike load is retried and a successful result is cached");
        api.Respond(Empty, Liked, Unavailable);
        await service.GetDislikedTrackIdsAsync("42");
        await service.GetLikedTrackIdsAsync("42");
        bool disliked = await service.DislikeTrackAsync("10:1");
        check(!disliked && service.IsTrackLiked("10") && api.Count("/dislikes/tracks/add-multiple") == 0,
            "A failed unlike stops the dislike sequence");
        api.Respond(Revision, Unavailable, Empty, Revision);
        disliked = await service.DislikeTrackAsync("10:1");
        check(!disliked && service.IsTrackLiked("10") && !service.IsTrackDisliked("10") &&
              api.Count("/likes/tracks/add-multiple") == 1, "A rejected dislike restores the previous like");
        api.Respond(Revision, Unavailable, Liked);
        disliked = await service.DislikeTrackAsync("10:1");
        check(disliked && !service.IsTrackLiked("10") && service.IsTrackDisliked("10") &&
              api.Count("/likes/tracks/add-multiple") == 1, "A committed dislike with a lost response is not reversed");

        var source = new SpotifyPlaylistData("test", "playlist", "Title", null, null,
            [new SpotifyTrackItem("Song", "Singer", 180000)]);
        api.Respond(Match, Match);
        var wrong = await spotify.ImportToYandexAsync(source with { Tracks = [new("Song", "Other Singer", 180000)] });
        check(wrong.FoundTracks == 0 && api.Count("/playlists/create") == 0, "No playlist for unrelated matches");
        api.Respond(Match, Unavailable);
        var failed = await spotify.ImportToYandexAsync(source);
        check(failed is { FoundTracks: 1, ConfirmedTracks: 0, CreatedPlaylist: null } &&
              api.LastBody.Contains("visibility=private"), "An unconfirmed private playlist is not a successful import");
        api.Respond(Match, Match, Playlist, Playlist, Unavailable,
            """{"result":{"uid":42,"kind":3,"revision":9,"tracks":[{"id":"10","track":{"id":"10"}}]}}""");
        var partial = await spotify.ImportToYandexAsync(source with { Tracks = [source.Tracks[0], source.Tracks[0]] }, isPublic: true);
        check(partial is { FoundTracks: 2, ConfirmedTracks: 1 } && api.LastCreate.Contains("visibility=public"),
            "Partial import verifies duplicate counts and honors explicit public visibility");

        api.Respond(Playlist, Revision, Unavailable);
        var added = await service.AddTracksToPlaylistAsync(42, 3,
            Enumerable.Range(1, 120).Select(i => (i.ToString(), (string?)null)));
        check(added == 50 && api.LastBody.Contains("\"at\":50") && api.LastBody.Contains("revision=9"),
            "Batch insertion stops on failure and retains the acknowledged count");
        api.Respond(Unavailable);
        api.BeforeResponse = () => service.SetOAuthToken("new-session");
        bool unliked = await service.UnlikePlaylistAsync(42, 3);
        check(!unliked && !service.IsPlaylistLiked(42, 3),
            "A failed playlist unlike from an old session cannot restore a like in the new account");
        check(api.Unexpected == 0 && api.Remaining == 0, "All library requests used the expected local responses");
    }

    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Queue<string> _responses = new();
        private readonly List<string> _paths = new();
        public string LastBody { get; private set; } = "";
        public string LastCreate { get; private set; } = "";
        public Action? BeforeResponse { get; set; }
        public int Unexpected { get; private set; }
        public int Remaining => _responses.Count;
        public int Count(string suffix) => _paths.Count(p => p.EndsWith(suffix, StringComparison.Ordinal));

        public void Respond(params string[] responses)
        {
            if (_responses.Count != 0) throw new InvalidOperationException("Unused response in the previous library scenario");
            foreach (var response in responses) _responses.Enqueue(response);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            _paths.Add(path);
            LastBody = request.Content == null ? "" : WebUtility.UrlDecode(await request.Content.ReadAsStringAsync(token));
            if (path.EndsWith("/playlists/create", StringComparison.Ordinal)) LastCreate = LastBody;
            if (!_responses.TryDequeue(out var payload))
            {
                Unexpected++;
                throw new InvalidOperationException($"Unexpected local request for {path}");
            }
            BeforeResponse?.Invoke();
            return payload == Unavailable
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) };
        }
    }
}
