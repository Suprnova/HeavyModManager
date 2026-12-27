using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.About;
using HeavyModManager.App.Bases;
using HeavyModManager.App.Creator;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Emulators;
using HeavyModManager.App.Home;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Launching;
using HeavyModManager.App.Library;
using HeavyModManager.App.Settings;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Launching;
using HeavyModManager.Core.Settings;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace HeavyModManager.App.Shell;

internal sealed partial class MainViewModel : ObservableObject
{
    private readonly BaseRepository repository;
    private readonly AboutViewModel about;
    private readonly BasesViewModel bases;
    private readonly HomeViewModel home;
    private readonly NavItem basesItem;
    private readonly NavItem settingsItem;

    /// <param name="repository">The bases in the data folder.</param>
    /// <param name="dataFolder">The data folder.</param>
    /// <param name="locator">Checks folders that the data folder could move to.</param>
    /// <param name="settings">Where the data folder is saved.</param>
    /// <param name="reopen">Replaces this with a new one for another data folder, and shows a message.</param>
    /// <param name="pickDolphin">Asks the player for Dolphin, and returns <see langword="null"/> if they cancel.</param>
    public MainViewModel(
        BaseRepository repository,
        string dataFolder,
        DataFolderLocator locator,
        SettingsFile settings,
        Action<string, Toast> reopen,
        Func<Task<string?>> pickDolphin)
    {
        this.repository = repository;
        GameLauncher launcher = new(dataFolder);
        DolphinLocation dolphin = new(settings, pickDolphin, ShowToast);
        GamePlayer player = new(
            dataFolder,
            (setup, emulator) => launcher.LaunchAsync(setup, emulator),
            dolphin,
            ShowToast,
            ShowDialog,
            () => Navigate(basesItem!),
            () => Navigate(settingsItem!),
            () => TryOpenFolder(Log.Folder));
        bases = new(repository, dataFolder, ShowToast, ShowDialog, OpenFolder, player);
        basesItem = new(Strings.NavBases, bases);
        GamePicker = new(ShowDialog, () => Navigate(basesItem));
        SettingsViewModel settingsPage = new(repository, dataFolder, locator, settings, dolphin, ShowAbout, TryOpenFolder, ShowToast, ShowDialog, reopen);
        settingsItem = new(Strings.NavSettings, settingsPage);
        home = new(player, () => Navigate(basesItem));
        bases.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(BasesViewModel.IsBusy))
                settingsPage.CanMove = player.CanPlay = !bases.IsBusy;
            if (e.PropertyName is nameof(BasesViewModel.Owned) && bases.Owned is { } owned)
            {
                GamePicker.Update(owned);
                UpdateHome();
            }
        };
        GamePicker.PropertyChanged += (_, _) => UpdateHome();
        about = new(ShowDialog);
        Home = new(Strings.NavHome, home);
        PrimaryItems = [Home, new(Strings.NavLibrary, new LibraryViewModel()), new(Strings.NavCreator, new CreatorViewModel())];
        SecondaryItems = [basesItem, settingsItem];
        Navigate(Home);
    }

    public NavItem Home { get; }

    public IReadOnlyList<NavItem> PrimaryItems { get; }

    public IReadOnlyList<NavItem> SecondaryItems { get; }

    public GamePickerViewModel GamePicker { get; }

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

    /// <summary>
    /// Loads the bases, says which ones need repair, then cleans up the data folder. Nothing else can be done without a base, so the page for importing one opens if there are none.
    /// </summary>
    /// <param name="moved">What to say if the data folder has just been moved, or <see langword="null"/> if it hasn't. The Settings page opens again then.</param>
    public async Task StartAsync(Toast? moved = null)
    {
        await bases.LoadAsync();
        if (moved is not null)
            Navigate(settingsItem);
        else if (bases.IsEmpty)
            Navigate(basesItem);
        if ((bases.DescribeDamage() ?? moved) is { } toast)
            ShowToast(toast);

        try
        {
            await repository.CleanUpAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Leftovers only take up space, and the next start tries again.
            Log.Warn("Couldn't clean up the data folder.", exception);
        }
    }

    private void UpdateHome() => home.FullGames = bases.Bases?
        .Select(card => card.Game)
        .OfType<GameCard>()
        .Where(card => !card.Game.IsOfficialRelease() && card.Game.Disc.Game == GamePicker.SelectedGame?.Value && card.Game.Disc.Platform == GamePicker.SelectedPlatform?.Value)
        .ToArray();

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
    private void CloseDialog()
    {
        if (Dialog is { CanClose: true })
            Dialog = null;
    }

    [RelayCommand]
    private void ConfirmDialog()
    {
        if (Dialog is not { CanConfirm: true } confirmed)
            return;

        Dialog = null;
        confirmed.Confirm();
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
        if (toast is not null)
            Log.Info($"Told the player: {toast.Text}");

        Toast = toast ?? Toast;
        IsToastOpen = toast is not null;
    }

    /// <summary>
    /// Says that something went wrong that nothing in the app expected, and offers the logs.
    /// </summary>
    public void ShowUnexpectedError()
    {
        // A dialog that can't be closed is still needed, and says how it ended itself.
        if (Dialog is null or { CanClose: true })
            ShowDialog(new MessageViewModel(Strings.UnexpectedErrorTitle, Strings.UnexpectedErrorMessage, Strings.OpenLogs, () => TryOpenFolder(Log.Folder), Strings.DialogClose));
    }

    private void TryOpenFolder(string path)
    {
        try
        {
            OpenFolder(path);
        }
        catch (Exception exception) when (exception is IOException or Win32Exception)
        {
            Log.Error($"Couldn't open \"{path}\".", exception);
            ShowToast(new(DisplayNames.Format(Strings.OpenFolderFailed, exception.Message), ToastKind.Error));
        }
    }

    private void ShowAbout() => CurrentPage = about;

    private void ShowDialog(DialogViewModel? dialog) => Dialog = dialog;

    private static void OpenFolder(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    // oldValue is null on the first assignment, despite the generated signature.
    partial void OnSelectedItemChanged(NavItem oldValue, NavItem newValue)
    {
        oldValue?.IsSelected = false;
        newValue.IsSelected = true;
    }
}
