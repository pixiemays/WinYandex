using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using YMusic.WinUI.Services;
using YMusic.WinUI.Services.Implementations;
using YMusic.WinUI.Services.Interfaces;
using YMusic.WinUI.ViewModels;

internal static class SessionChecks
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("WinYandex-Session-");
        try
        {
            await CheckHistoryAsync(temp.FullName, check);
            await CheckAuthorizationAsync(check);
            await CheckSessionAsync(temp.FullName, check);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static async Task CheckHistoryAsync(string root, Action<bool, string> check)
    {
        File.WriteAllText(Path.Combine(root, "recent_searches.json"), "[\"unowned\"]");
        var history = new SearchHistoryStore(root);
        check(history.Load(42).Length == 0, "Legacy history is not assigned to a new account");
        await history.SaveAsync(42, ["first"]);
        check(history.Load(43).Length == 0 && history.Load(0).Length == 0, "History is account-specific");
        await history.SaveAsync(43, ["second"]);
        for (int i = 0; i < 50; i++) _ = history.SaveAsync(42, [i.ToString()]);
        _ = history.SaveAsync(42, []);
        history.Flush();
        history = new SearchHistoryStore(root);
        check(history.Load(42).Length == 0 && history.Load(43).SequenceEqual(["second"]),
            "Clear wins over previous writes after restart and preserves the other account");
    }

    private static async Task CheckAuthorizationAsync(Action<bool, string> check)
    {
        const string callback = "https://music.yandex.ru/";
        var oauth = new YandexOAuth("test-client", callback);
        var parameters = HttpUtility.ParseQueryString(oauth.AuthorizationUri.Query);
        string suffix = $"?code=example&state={parameters["state"]}";
        check(parameters["response_type"] == "code" && parameters["code_challenge_method"] == "S256" &&
              !string.IsNullOrEmpty(parameters["state"]), "OAuth requests a code, state and S256");
        string[] wrong = ["http://music.yandex.ru/", "https://example.org/", "https://music.yandex.ru:444/",
                          "https://user@music.yandex.ru/", callback + "wrong"];
        check(wrong.All(path => !oauth.TryTakeCode(path + suffix, out _)), "Unexpected redirect URIs are rejected");
        check(!new YandexOAuth("test-client", callback).TryTakeCode(callback + suffix, out _),
            "An old callback cannot be reused for a different attempt");
        check(!oauth.TryTakeCode(callback + suffix + "&code=second", out _) &&
              !oauth.TryTakeCode(callback + suffix + "&state=extra", out _) &&
              !oauth.TryTakeCode(callback + "#access_token=test", out _), "Ambiguous callbacks and tokens are rejected");
        check(oauth.TryTakeCode(callback + suffix, out string code) && !oauth.TryTakeCode(callback + suffix, out _),
            "A valid redirect is accepted exactly once");

        var server = new FakeServer();
        using var http = new HttpClient(server);
        var token = await oauth.ExchangeAsync(code, CancellationToken.None, http);
        var form = HttpUtility.ParseQueryString(server.Form);
        string challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"]!)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        check(challenge == parameters["code_challenge"] && form["code"] == "example" &&
              form["client_id"] == "test-client" && token == "mock-session", "Code exchange uses this attempt's verifier");
    }

    private static async Task CheckSessionAsync(string root, Action<bool, string> check)
    {
        var server = new FakeServer();
        using var client = new HttpClient(server);
        var credentials = new MemoryAccount();
        using var api = new YandexMusicService(credentials, client);
        var player = new DummyPlayer();
        var login = new LoginViewModel(api, credentials, player);
        check(await login.LoginWithOAuthTokenAsync("session-A") && credentials.UserId == "42",
            "A valid profile establishes a session");
        check(api.IsTrackDisliked("57") && api.IsTrackLiked("73"), "Login restores both sets of preferences");

        var search = new SearchViewModel(api, player, null!, new DummySync());
        await search.PerformSearchAsync("artist");
        check(search.BestResult?.Artist?.Id == 7 && server.BriefRequests == 1,
            "Best artist preview and upcoming releases share a single request");
        await search.PerformSearchAsync("artist again");
        check(server.BriefRequests == 2 && server.PresaveRequests == 1,
            "A subsequent search reuses only the short-lived presave list");
        search.SwitchAccount(null);
        check(!search.HasResults && !search.HasSearched, "Search results are removed on logout");

        using var cache = new AudioCacheService(new SettingsService(api, root), client, Path.Combine(root, "cache"));
        var likes = new LikedTracksViewModel(api, player, credentials, cache, new DummySync());
        var loading = likes.LoadTracksAsync();
        var unauthorized = api.GetPlaylistWithTracksAsync(42, 3);
        await Task.WhenAll(server.LikesStarted.Task, server.RequestStarted.Task).WaitAsync(TimeSpan.FromSeconds(5));
        var old = api.SessionToken;
        login.LogoutCommand.Execute(null);
        likes.Reset();
        check(old.IsCancellationRequested && !credentials.HasToken() && api.CurrentToken == null &&
              !api.IsTrackDisliked("57") && !api.IsTrackLiked("73"), "Logout cancels requests and clears credentials and preferences");
        await api.GetPlaylistWithTracksAsync(42, 2);
        check(server.Anonymous, "API calls after logout carry no authorization header");

        credentials.SaveToken("session-B", "43");
        api.SetOAuthToken("session-B");
        server.Resume.SetResult();
        try { await unauthorized; } catch (OperationCanceledException) { }
        await loading;
        check(credentials.GetToken() == "session-B" && api.CurrentToken == "session-B",
            "An old HTTP 401 cannot log out the next account");
        check(!likes.HasLoaded && likes.FilteredTracks.Count == 0 && !likes.IsBusy,
            "An old track list cannot populate the next account");
        try { await api.GetPlaylistWithTracksAsync(43, 4); } catch (OperationCanceledException) { }
        check(!credentials.HasToken() && api.CurrentToken == null, "A current HTTP 401 still expires its own session");
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        internal readonly TaskCompletionSource RequestStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource LikesStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int BriefRequests;
        internal int PresaveRequests;
        internal bool Anonymous;
        internal string Form = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value) };
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/token":
                    Form = await request.Content!.ReadAsStringAsync(token);
                    return Json("""{"access_token":"mock-session"}""");
                case "/account/status": return Json("""{"result":{"account":{"uid":42}}}""");
                case "/search":
                    return Json("""
                        {"result":{"best":{"type":"artist","result":{"id":7,"name":"Artist"}},
                            "artists":{"results":[{"id":7,"name":"Artist"}]}}}
                        """);
                case "/artists/7/brief-info":
                    BriefRequests++;
                    return Json("""{"result":{}}""");
                case "/users/42/presaves":
                    PresaveRequests++;
                    return Json("""{"result":{}}""");
                case "/info": return Json("{}");
                case "/users/42/likes/tracks": return Json("""{"result":{"tracks":[{"id":"73"}]}}""");
                case "/users/42/dislikes/tracks": return Json("""{"result":{"tracks":[{"id":"57"}]}}""");
                case "/users/42/playlists/2":
                    Anonymous = request.Headers.Authorization == null;
                    return Json("""{"result":{"tracks":[]}}""");
                // Deliberately ignore cancellation to model a response already in flight.
                case "/users/42/playlists/3":
                    RequestStarted.TrySetResult();
                    await Resume.Task;
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                case "/users/43/playlists/4": return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                case "/tracks":
                    LikesStarted.TrySetResult();
                    await Resume.Task;
                    return Json("""{"result":[{"id":"73","title":"Account A"}]}""");
                default: throw new InvalidOperationException(request.RequestUri.AbsolutePath);
            }
        }
    }
}
