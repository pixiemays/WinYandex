#nullable enable

using Microsoft.UI.Xaml.Controls;
using YMusic.WinUI.ViewModels;

namespace YMusic.WinUI.Views.Controls.Settings;

public sealed partial class ProfileSettingsSection : UserControl
{
    public ProfileViewModel ViewModel => (ProfileViewModel)DataContext;

    public ProfileSettingsSection()
    {
        InitializeComponent();
        Unloaded += (_, _) => Bindings.StopTracking();
    }

    public string FormatLogin(string? login)
    {
        return string.IsNullOrWhiteSpace(login) ? string.Empty : $"@{login}";
    }

    public string FormatUid(string? uid)
    {
        return string.IsNullOrWhiteSpace(uid) ? string.Empty : $"UID: {uid}";
    }

    public Microsoft.UI.Xaml.Visibility HasEmail(string? email)
    {
        return !string.IsNullOrWhiteSpace(email) ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    }
}
