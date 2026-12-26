using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.About;
using HeavyModManager.App.Bases;
using HeavyModManager.App.Creator;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Home;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Library;
using HeavyModManager.App.Settings;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Games;
using System.Diagnostics.CodeAnalysis;

namespace HeavyModManager.App.Shell;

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
    [NotifyPropertyChangedFor(nameof(HasTopBar), nameof(HasSearch))]
    public partial ObservableObject CurrentPage { get; private set; }

    /// <summary>
    /// Whether <see cref="CurrentPage"/> shows the top bar, which switches between games and platforms.
    /// </summary>
    public bool HasTopBar => CurrentPage is HomeViewModel or LibraryViewModel;

    /// <summary>
    /// Whether the top bar shows the search box.
    /// </summary>
    public bool HasSearch => CurrentPage is HomeViewModel;

    public IReadOnlyList<Game> Games { get; } = [.. Enum.GetValues<Game>().Where(game => game is not Game.Unknown)];

    public IReadOnlyList<Platform> Platforms { get; } = [.. Enum.GetValues<Platform>().Where(platform => platform is not Platform.Unknown)];

    /// <summary>
    /// The game whose mods, setups and saves the pages show.
    /// </summary>
    [ObservableProperty]
    public partial Game SelectedGame { get; set; } = Game.Bfbb;

    /// <summary>
    /// The platform of <see cref="SelectedGame"/> whose mods, setups and saves the pages show.
    /// </summary>
    [ObservableProperty]
    public partial Platform SelectedPlatform { get; set; } = Platform.GameCube;

    [RelayCommand]
    [MemberNotNull(nameof(SelectedItem), nameof(CurrentPage))]
    private void Navigate(NavItem item)
    {
        SelectedItem = item;
        CurrentPage = item.Page;
        CloseToast();
    }

    /// <summary>
    /// The dialog over the window, or <see langword="null"/> when none is open.
    /// </summary>
    [ObservableProperty]
    public partial DialogViewModel? Dialog { get; private set; }

    [RelayCommand]
    private void CloseDialog() => Dialog = null;

    [RelayCommand]
    private void ConfirmDialog()
    {
        DialogViewModel? confirmed = Dialog;
        Dialog = null;
        confirmed?.Confirm();
    }

    /// <summary>
    /// The latest message over the page. It stays after it closes, so that it can fade out.
    /// </summary>
    [ObservableProperty]
    public partial Toast? Toast { get; private set; }

    [ObservableProperty]
    public partial bool IsToastOpen { get; private set; }

    [RelayCommand]
    private void CloseToast() => IsToastOpen = false;

    /// <summary>
    /// Shows a message in place of the current one.
    /// </summary>
    /// <param name="toast">The message, or <see langword="null"/> to only close the current one.</param>
    public void ShowToast(Toast? toast)
    {
        Toast = toast ?? Toast;
        IsToastOpen = toast is not null;
    }

    private void ShowAbout() => CurrentPage = about;

    private void ShowDialog(DialogViewModel dialog) => Dialog = dialog;

    // oldValue is null on the first assignment, despite the generated signature.
    partial void OnSelectedItemChanged(NavItem oldValue, NavItem newValue)
    {
        oldValue?.IsSelected = false;
        newValue.IsSelected = true;
    }
}
