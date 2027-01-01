#nullable enable

using Microsoft.UI.Xaml.Controls;
using YMusic.WinUI.ViewModels;

namespace YMusic.WinUI.Views.Controls.Settings;

public sealed partial class SystemSettingsSection : UserControl
{
    public ProfileViewModel ViewModel => (ProfileViewModel)DataContext;

    public SystemSettingsSection()
    {
        InitializeComponent();
        Unloaded += (_, _) => Bindings.StopTracking();
    }
}
