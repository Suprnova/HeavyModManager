using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Lang;
using System.Diagnostics.CodeAnalysis;

namespace HeavyModManager.App.ViewModels;

internal sealed partial class MainViewModel : ObservableObject
{
    private readonly AboutViewModel about;

    public MainViewModel()
    {
        about = new(ShowDialog);
        Home = new(Strings.NavHome, new HomeViewModel());
        PrimaryItems = [Home, new(Strings.NavLibrary, new LibraryViewModel()), new(Strings.NavCreator, new CreatorViewModel())];
        SecondaryItems = [new(Strings.NavBases, new BasesViewModel()), new(Strings.NavSettings, new SettingsViewModel(ShowAbout))];
        Navigate(Home);
    }

    public NavItem Home { get; }

    public IReadOnlyList<NavItem> PrimaryItems { get; }

    public IReadOnlyList<NavItem> SecondaryItems { get; }

    [ObservableProperty]
    public partial NavItem SelectedItem { get; private set; }

    /// <summary>
    /// The page on screen. Usually <see cref="SelectedItem"/>'s page, but a page reached from
    /// inside another keeps its parent selected.
    /// </summary>
    [ObservableProperty]
    public partial ObservableObject CurrentPage { get; private set; }

    [RelayCommand]
    [MemberNotNull(nameof(SelectedItem), nameof(CurrentPage))]
    private void Navigate(NavItem item)
    {
        SelectedItem = item;
        CurrentPage = item.Page;
    }

    /// <summary>
    /// The dialog over the window, or <see langword="null"/> when none is open.
    /// </summary>
    [ObservableProperty]
    public partial DialogViewModel? Dialog { get; private set; }

    [RelayCommand]
    private void CloseDialog() => Dialog = null;

    private void ShowAbout() => CurrentPage = about;

    private void ShowDialog(DialogViewModel dialog) => Dialog = dialog;

    // oldValue is null on the first assignment, despite the generated signature.
    partial void OnSelectedItemChanged(NavItem oldValue, NavItem newValue)
    {
        oldValue?.IsSelected = false;
        newValue.IsSelected = true;
    }
}
