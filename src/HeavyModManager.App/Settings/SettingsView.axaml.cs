using Avalonia.Controls;
using Avalonia.Interactivity;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Pickers;

namespace HeavyModManager.App.Settings;

internal sealed partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private async void MoveFolder(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window
            && await FolderPicker.PickAsync(window, Strings.OnboardingTitle) is { } path
            && DataContext is SettingsViewModel settings)
        {
            await settings.ChooseFolderAsync(path);
        }
    }
}
