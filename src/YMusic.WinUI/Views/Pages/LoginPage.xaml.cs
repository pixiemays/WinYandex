#nullable enable

using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.DataTransfer;
using YMusic.WinUI.Services;
using YMusic.WinUI.ViewModels;

namespace YMusic.WinUI.Views.Pages;

public sealed partial class LoginPage : Page
{
    private YandexOAuth? _attempt;
    private CancellationTokenSource? _lifetime;
    private bool _embedded;

    public LoginViewModel ViewModel { get; }

    public LoginPage()
    {
        ViewModel = App.GetService<LoginViewModel>();
        InitializeComponent();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e) => EndAttempt();

    private YandexOAuth BeginAttempt(bool embedded)
    {
        EndAttempt();
        ViewModel.ClearError();
        _attempt = new YandexOAuth(EnvironmentConfig.YandexClientId,
            EnvironmentConfig.Get("YANDEX_REDIRECT_URI", "https://music.yandex.ru/"));
        _lifetime = new CancellationTokenSource();
        _embedded = embedded;
        InitialLoginPanel.Visibility = Visibility.Collapsed;
        BrowserWaitingPanel.Visibility = embedded ? Visibility.Collapsed : Visibility.Visible;
        BrowserWaitingProgressRing.IsActive = !embedded;
        OAuthOverlay.Visibility = embedded ? Visibility.Visible : Visibility.Collapsed;
        WebViewProgressRing.IsActive = embedded;
        return _attempt;
    }

    private void EndAttempt()
    {
        _attempt = null;
        _lifetime?.Cancel();
        _lifetime?.Dispose();
        _lifetime = null;
        if (_embedded)
        {
            _embedded = false;
            try { OAuthWebView.CoreWebView2?.Stop(); }
            catch (InvalidOperationException) { }
        }
        WebViewProgressRing.IsActive = false;
        BrowserWaitingProgressRing.IsActive = false;
        BrowserWaitingPanel.Visibility = Visibility.Collapsed;
        OAuthOverlay.Visibility = Visibility.Collapsed;
        InitialLoginPanel.Visibility = Visibility.Visible;
    }

    private void SignInWithBrowserButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsBusy) return;
        try
        {
            var attempt = BeginAttempt(embedded: false);
            Process.Start(new ProcessStartInfo(attempt.AuthorizationUri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            EndAttempt();
            ViewModel.SetError("Не удалось открыть браузер. Проверьте настройки входа.");
        }
    }

    private void ReopenBrowserButton_Click(object sender, RoutedEventArgs e) =>
        SignInWithBrowserButton_Click(sender, e);

    private void CancelBrowserAuthButton_Click(object sender, RoutedEventArgs e) => EndAttempt();

    private async void PasteFromClipboardButton_Click(object sender, RoutedEventArgs e)
    {
        var attempt = _attempt;
        if (attempt == null || _embedded || _lifetime == null) return;
        try
        {
            var data = Clipboard.GetContent();
            var text = data.Contains(StandardDataFormats.Text) ? (await data.GetTextAsync()).Trim() : string.Empty;
            if (attempt != _attempt || _lifetime == null) return;
            if (!attempt.TryTakeCode(text, out string code))
            {
                ViewModel.SetError("Скопируйте полную ссылку после входа. Если она устарела, откройте браузер повторно.");
                return;
            }

            await CompleteAttemptAsync(attempt, code, _lifetime.Token);
        }
        catch
        {
            if (_attempt == attempt) ViewModel.SetError("Не удалось прочитать буфер обмена.");
        }
    }

    private async void SignInWithEmbeddedButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsBusy) return;
        YandexOAuth? attempt = null;
        try
        {
            attempt = BeginAttempt(embedded: true);
            await OAuthWebView.EnsureCoreWebView2Async();
            if (_attempt != attempt) return;
            OAuthWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            OAuthWebView.Source = attempt.AuthorizationUri;
        }
        catch
        {
            if (_attempt != attempt) return;
            EndAttempt();
            ViewModel.SetError("Не удалось запустить встроенный браузер. Проверьте настройки входа.");
        }
    }

    private void CancelOAuthButton_Click(object sender, RoutedEventArgs e) => EndAttempt();

    private void OAuthWebView_NavigationStarting(WebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        var attempt = _attempt;
        if (!_embedded || attempt == null || _lifetime == null || !attempt.IsRedirect(args.Uri)) return;

        args.Cancel = true;
        var token = _lifetime.Token;
        if (attempt.TryTakeCode(args.Uri, out string code))
            DispatcherQueue.TryEnqueue(() => _ = CompleteAttemptAsync(attempt, code, token));
        else
            DispatcherQueue.TryEnqueue(() =>
            {
                if (token.IsCancellationRequested) return;
                EndAttempt();
                ViewModel.SetError("Не удалось подтвердить вход. Повторите авторизацию.");
            });
    }

    private void OAuthWebView_NavigationCompleted(WebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        WebViewProgressRing.IsActive = false;
    }

    private async Task CompleteAttemptAsync(YandexOAuth attempt, string code, CancellationToken token)
    {
        if (token.IsCancellationRequested) return;
        _attempt = null;
        try
        {
            var accessToken = await attempt.ExchangeAsync(code, token);
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(accessToken))
                ViewModel.SetError("Не удалось получить токен. Повторите вход через браузер.");
            else
                await ViewModel.LoginWithOAuthTokenAsync(accessToken, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch
        {
            if (!token.IsCancellationRequested) ViewModel.SetError("Ошибка подтверждения входа. Попробуйте снова.");
        }
        finally
        {
            if (!token.IsCancellationRequested) EndAttempt();
        }
    }
}
