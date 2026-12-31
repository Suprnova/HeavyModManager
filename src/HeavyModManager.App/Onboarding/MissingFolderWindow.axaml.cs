using Avalonia.Controls;
using Avalonia.Interactivity;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Pickers;

namespace HeavyModManager.App.Onboarding;

internal sealed partial class MissingFolderWindow : Window
{
    public MissingFolderWindow() => InitializeComponent();

    private async void ChooseFolder(object? sender, RoutedEventArgs e)
    {
        if (await FolderPicker.PickAsync(this, Strings.MissingFolderChoose) is { } path && DataContext is MissingFolderViewModel missing)
            await missing.ChooseAsync(path);
    }
}
