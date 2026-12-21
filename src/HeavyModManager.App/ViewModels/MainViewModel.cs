using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Lang;

namespace HeavyModManager.App.ViewModels;

internal sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel()
    {
        Home = new(Strings.NavHome, new HomeViewModel());
        PrimaryItems = [Home, new(Strings.NavLibrary, new LibraryViewModel()), new(Strings.NavCreator, new CreatorViewModel())];
        SecondaryItems = [new(Strings.NavBases, new BasesViewModel()), new(Strings.NavSettings, new SettingsViewModel())];
        SelectedItem = Home;
    }

    public NavItem Home { get; }

    public IReadOnlyList<NavItem> PrimaryItems { get; }

    public IReadOnlyList<NavItem> SecondaryItems { get; }

    [ObservableProperty]
    public partial NavItem SelectedItem { get; private set; }

    [RelayCommand]
    private void Navigate(NavItem item) => SelectedItem = item;

    // oldValue is null on the first assignment, despite the generated signature.
    partial void OnSelectedItemChanged(NavItem oldValue, NavItem newValue)
    {
        oldValue?.IsSelected = false;
        newValue.IsSelected = true;
    }
}
