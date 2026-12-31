#nullable enable

using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;

namespace YMusic.WinUI.Services;

// A fresh instance belongs to exactly one external browser or WebView sign-in.
internal sealed class YandexOAuth
{
    private static readonly HttpClient TokenClient = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private readonly string _clientId;
    private readonly Uri _redirect;
    private readonly string _state = Base64Url(RandomNumberGenerator.GetBytes(32));
    private readonly string _verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
    private readonly long _expires = Environment.TickCount64 + 10 * 60_000;
    private int _used;

    public Uri AuthorizationUri { get; }

    public YandexOAuth(string clientId, string redirectUri)
    {
        _clientId = clientId;
        _redirect = new Uri(redirectUri, UriKind.Absolute);
        if (_redirect.Scheme != Uri.UriSchemeHttps || !_redirect.IsDefaultPort ||
            _redirect.UserInfo.Length != 0 || _redirect.Query.Length != 0 || _redirect.Fragment.Length != 0)
            throw new ArgumentException("Expected an HTTPS redirect URI without credentials, query or fragment.");

        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(_verifier)));
        AuthorizationUri = new Uri("https://oauth.yandex.ru/authorize?response_type=code" +
            $"&client_id={Uri.EscapeDataString(clientId)}&redirect_uri={Uri.EscapeDataString(_redirect.AbsoluteUri)}" +
            $"&state={_state}&code_challenge={challenge}&code_challenge_method=S256");
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public bool IsRedirect(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == _redirect.Scheme && uri.IdnHost == _redirect.IdnHost && uri.IsDefaultPort &&
        uri.UserInfo.Length == 0 && uri.AbsolutePath == _redirect.AbsolutePath;

    public bool TryTakeCode(string value, out string code)
    {
        code = string.Empty;
        if (Environment.TickCount64 >= _expires || !IsRedirect(value)) return false;
        var uri = new Uri(value);
        if (uri.Fragment.Length != 0) return false;
        var data = HttpUtility.ParseQueryString(uri.Query);
        if (data.GetValues("state") is not [var state] || state != _state ||
            data.GetValues("code") is not [var result] || string.IsNullOrWhiteSpace(result) ||
            data["error"] != null || data["access_token"] != null ||
            Interlocked.Exchange(ref _used, 1) != 0) return false;

        code = result;
        return true;
    }

    public async Task<string?> ExchangeAsync(string code, CancellationToken cancellationToken, HttpClient? client = null)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = _clientId,
            ["code_verifier"] = _verifier
        });
        using var response = await (client ?? TokenClient).PostAsync("https://oauth.yandex.ru/token", form, cancellationToken)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        cancellationToken.ThrowIfCancellationRequested();
        return json.RootElement.TryGetProperty("access_token", out var token) ? token.GetString() : null;
    }
}
