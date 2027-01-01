#nullable enable

using Microsoft.UI.Xaml.Controls;
using YMusic.WinUI.ViewModels;

namespace YMusic.WinUI.Views.Controls.Settings;

public sealed partial class StorageSettingsSection : UserControl
{
    public ProfileViewModel ViewModel => (ProfileViewModel)DataContext;

    public StorageSettingsSection()
    {
        InitializeComponent();
        Unloaded += (_, _) => Bindings.StopTracking();
    }
}
