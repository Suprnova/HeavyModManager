using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HeavyModManager.App.Settings;

internal sealed partial class SettingsViewModel(Action showAbout) : ObservableObject
{
    [RelayCommand]
    private void ShowAbout() => showAbout();
}
