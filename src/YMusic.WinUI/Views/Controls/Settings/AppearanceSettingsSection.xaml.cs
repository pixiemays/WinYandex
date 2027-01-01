#nullable enable

using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using YMusic.WinUI.ViewModels;

namespace YMusic.WinUI.Views.Controls.Settings;

public sealed partial class AppearanceSettingsSection : UserControl
{
    public ProfileViewModel ViewModel => (ProfileViewModel)DataContext;

    public AppearanceSettingsSection()
    {
        InitializeComponent();
        Unloaded += (_, _) => Bindings.StopTracking();
    }

    private void AccentPreset_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is Button b)
        {
            var preset = (b.Tag as YMusic.WinUI.Services.Interfaces.AccentPreset)
                      ?? (b.DataContext as YMusic.WinUI.Services.Interfaces.AccentPreset);
            if (preset != null)
            {
                ViewModel.SelectAccentCommand.Execute(preset);
            }
        }
    }

    private void InstallCommunityTheme_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is Button b)
        {
            var item = (b.Tag as YMusic.WinUI.Models.CommunityThemeItem) ?? (b.DataContext as YMusic.WinUI.Models.CommunityThemeItem);
            if (item != null)
            {
                ViewModel.InstallCommunityThemeCommand.Execute(item);
            }
        }
    }

    private async void OpenCommunityThemeLink_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        if (sender is FrameworkElement elem)
        {
            var item = (elem.Tag as YMusic.WinUI.Models.CommunityThemeItem) ?? (elem.DataContext as YMusic.WinUI.Models.CommunityThemeItem);
            if (item != null)
            {
                string url = !string.IsNullOrWhiteSpace(item.ThemePageUrl)
                    ? item.ThemePageUrl
                    : (!string.IsNullOrWhiteSpace(item.PreviewUrl) ? item.PreviewUrl : "https://github.com/pixiemays/winyandex-themes");
                try
                {
                    await Windows.System.Launcher.LaunchUriAsync(new Uri(url));
                }
                catch { }
            }
        }
    }

    private void PreviewImage_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement elem)
        {
            var item = (elem.Tag as YMusic.WinUI.Models.CommunityThemeItem) ?? (elem.DataContext as YMusic.WinUI.Models.CommunityThemeItem);
            if (item != null && !string.IsNullOrWhiteSpace(item.PreviewUrl))
            {
                var shellVm = App.GetService<ShellViewModel>();
                shellVm.OpenThemePreview(item);
            }
        }
    }

    private async void OpenCommunityCatalog_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri("https://github.com/pixiemays/winyandex-themes"));
        }
        catch { }
    }
}
