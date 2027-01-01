#nullable enable

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YMusic.WinUI.Models;
using YMusic.WinUI.Services.Interfaces;

namespace YMusic.WinUI.ViewModels;

public sealed partial class LoginViewModel : BaseViewModel
{
    private readonly IYandexMusicService _musicService;
    private readonly ICredentialStorageService _credentialStorage;
    private readonly IAudioPlayerService _audioPlayer;

    [ObservableProperty]
    private string _tokenInput = string.Empty;

    [ObservableProperty]
    private UserProfile? _currentUser;

    [ObservableProperty]
    private bool _isLoggedIn;

    public string SignInTitle => App.Loc["Login_Title"];
    public string SignInDescription => App.Loc["Login_SignInDescription"];
    public string AuthErrorTitle => App.Loc["Login_AuthErrorTitle"];
    public string BrowserSignIn => App.Loc["Login_BrowserSignIn"];
    public string BrowserHint => App.Loc["Login_BrowserHint"];
    public string PasswordNotice => App.Loc["Login_PasswordNotice"];
    public string OrLabel => App.Loc["Login_OrLabel"];
    public string EmbeddedSignIn => App.Loc["Login_EmbeddedSignIn"];
    public string EnterTokenHeader => App.Loc["Login_EnterTokenHeader"];
    public string TokenHint => App.Loc["Login_TokenHint"];
    public string TokenSignIn => App.Loc["Login_TokenSignIn"];
    public string WaitingTitle => App.Loc["Login_WaitingTitle"];
    public string WaitingHint => App.Loc["Login_WaitingHint"];
    public string AllowAccessHint => App.Loc["Login_AllowAccessHint"];
    public string CopyUrlHint => App.Loc["Login_CopyUrlHint"];
    public string PasteLinkText => App.Loc["Login_PasteLinkText"];
    public string OpenBrowserText => App.Loc["Login_OpenBrowserText"];
    public string CancelText => App.Loc["Login_CancelText"];
    public string BackText => App.Loc["Login_BackText"];
    public string SecureConnectionText => App.Loc["Login_SecureConnectionText"];

    private string? _errorKey;
    private string? _errorDetail;
    private string? _localizedError;

    public void ShowLoginError(string key, string? detail = null)
    {
        RunOnUi(() =>
        {
            _errorKey = key;
            _errorDetail = detail;
            _localizedError = detail == null ? App.Loc[key] : App.Loc.GetString(key, detail);
            ErrorMessage = _localizedError;
        });
    }

    protected override void OnLanguageChanged()
    {
        if (_errorKey != null && ErrorMessage == _localizedError)
            ShowLoginError(_errorKey, _errorDetail);

        OnPropertyChanged(nameof(SignInTitle));
        OnPropertyChanged(nameof(SignInDescription));
        OnPropertyChanged(nameof(AuthErrorTitle));
        OnPropertyChanged(nameof(BrowserSignIn));
        OnPropertyChanged(nameof(BrowserHint));
        OnPropertyChanged(nameof(PasswordNotice));
        OnPropertyChanged(nameof(OrLabel));
        OnPropertyChanged(nameof(EmbeddedSignIn));
        OnPropertyChanged(nameof(EnterTokenHeader));
        OnPropertyChanged(nameof(TokenHint));
        OnPropertyChanged(nameof(TokenSignIn));
        OnPropertyChanged(nameof(WaitingTitle));
        OnPropertyChanged(nameof(WaitingHint));
        OnPropertyChanged(nameof(AllowAccessHint));
        OnPropertyChanged(nameof(CopyUrlHint));
        OnPropertyChanged(nameof(PasteLinkText));
        OnPropertyChanged(nameof(OpenBrowserText));
        OnPropertyChanged(nameof(CancelText));
        OnPropertyChanged(nameof(BackText));
        OnPropertyChanged(nameof(SecureConnectionText));
    }

    public event EventHandler? LoginSucceeded;
    public event EventHandler? LoggedOut;

    public LoginViewModel(
        IYandexMusicService musicService,
        ICredentialStorageService credentialStorage,
        IAudioPlayerService audioPlayer)
    {
        _musicService = musicService;
        _credentialStorage = credentialStorage;
        _audioPlayer = audioPlayer;

        _musicService.UnauthorizedResponseReceived += (_, session) => RunOnUi(() =>
        {
            if (_musicService.SessionToken == session) EndSession(expired: true);
        });
    }

    public async Task CheckExistingLoginAsync()
    {
        string? storedToken = _credentialStorage.GetToken();
        if (string.IsNullOrWhiteSpace(storedToken))
        {
            RunOnUi(() => IsLoggedIn = false);
            return;
        }

        SetBusy(true);
        ClearError();

        try
        {
            _musicService.SetOAuthToken(storedToken);
            var session = _musicService.SessionToken;
            var profile = await _musicService.GetAccountStatusAsync(session);
            if (session != _musicService.SessionToken) return;

            if (profile != null && !string.IsNullOrWhiteSpace(profile.UserId))
            {
                _credentialStorage.SaveUserId(profile.UserId);
                RunOnUi(() =>
                {
                    CurrentUser = profile;
                    IsLoggedIn = true;
                });
            }
            else
            {
                RunOnUi(() =>
                {
                    IsLoggedIn = false;
                    ShowLoginError("Login_ConnectionFailed");
                });
            }
        }
        catch (Exception ex)
        {
            RunOnUi(() =>
            {
                ShowLoginError("Login_CheckFailed", ex.Message);
                IsLoggedIn = false;
            });
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    public async Task<bool> LoginWithOAuthTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            ShowLoginError("Login_EmptyToken");
            return false;
        }

        SetBusy(true);
        ClearError();
        string trimmedToken = token.Trim();
        _musicService.SetOAuthToken(trimmedToken);
        var session = _musicService.SessionToken;
        bool saved = false;
        try
        {
            var (profile, error) = await _musicService.GetAccountStatusDetailedAsync(session);
            if (session != _musicService.SessionToken) return false;
            if (profile == null || string.IsNullOrWhiteSpace(profile.UserId))
            {
                if (error != null) SetError(error);
                else ShowLoginError("Login_InvalidToken");
                return false;
            }

            _credentialStorage.SaveToken(trimmedToken, profile.UserId);
            saved = true;

            RunOnUi(() =>
            {
                if (session != _musicService.SessionToken) return;
                CurrentUser = profile;
                IsLoggedIn = true;
                TokenInput = string.Empty;
                LoginSucceeded?.Invoke(this, EventArgs.Empty);
                _ = LoadPreferencesAsync(_musicService, session);
            });

            return true;
        }
        catch (Exception ex)
        {
            if (session == _musicService.SessionToken) ShowLoginError("Login_SignInFailed", ex.Message);
            return false;
        }
        finally
        {
            if (!saved && session == _musicService.SessionToken) _musicService.SetOAuthToken(string.Empty);
            SetBusy(false);
        }
    }

    internal static async Task LoadPreferencesAsync(IYandexMusicService service, CancellationToken session)
    {
        try
        {
            await Task.WhenAll(service.EnsureLikedTracksLoadedAsync(session),
                               service.EnsureDislikedTracksLoadedAsync(session));
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Failed to load track preferences: {ex.Message}"); }
    }

    [RelayCommand]
    private async Task LoginWithTokenAsync()
    {
        if (string.IsNullOrWhiteSpace(TokenInput))
        {
            ShowLoginError("Login_TokenRequired");
            return;
        }

        await LoginWithOAuthTokenAsync(TokenInput);
    }

    [RelayCommand]
    private void Logout() => EndSession(expired: false);

    private void EndSession(bool expired)
    {
        _musicService.SetOAuthToken(string.Empty);
        _credentialStorage.RemoveToken();
        _audioPlayer.StopAndClear();
        RunOnUi(() =>
        {
            CurrentUser = null;
            IsLoggedIn = false;
            TokenInput = string.Empty;
            if (expired) ShowLoginError("Login_SessionExpired");
            else ClearError();
            LoggedOut?.Invoke(this, EventArgs.Empty);
        });
    }
}
