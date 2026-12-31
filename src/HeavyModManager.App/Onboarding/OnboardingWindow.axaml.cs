using Avalonia.Controls;
using Avalonia.Interactivity;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Pickers;

namespace HeavyModManager.App.Onboarding;

internal sealed partial class OnboardingWindow : Window
{
    public OnboardingWindow() => InitializeComponent();

    private async void Browse(object? sender, RoutedEventArgs e)
    {
        if (await FolderPicker.PickAsync(this, Strings.OnboardingTitle) is { } path && DataContext is OnboardingViewModel onboarding)
            await onboarding.ChooseAsync(path);
    }
}
