using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Emulators;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App.Settings;

/// <summary>
/// Changes how the app works, and where it keeps the player's games.
/// </summary>
/// <param name="repository">The bases in the data folder.</param>
/// <param name="dataFolder">The data folder.</param>
/// <param name="locator">Checks folders.</param>
/// <param name="settings">Where the data folder is saved.</param>
/// <param name="dolphin">Where Dolphin is.</param>
/// <param name="showAbout">Opens the About page.</param>
/// <param name="openFolder">Opens a folder, or says why it can't be opened.</param>
/// <param name="showToast">Shows a message.</param>
/// <param name="showDialog">Shows a dialog, or closes the current one.</param>
/// <param name="reopen">Makes the app start over with a new data folder, and shows a message.</param>
internal sealed partial class SettingsViewModel(
    BaseRepository repository,
    string dataFolder,
    DataFolderLocator locator,
    SettingsFile settings,
    DolphinLocation dolphin,
    Action showAbout,
    Action<string> openFolder,
    Action<Toast?> showToast,
    Action<DialogViewModel?> showDialog,
    Action<string, Toast> reopen) : ObservableObject
{
    public string DataFolder { get; } = dataFolder;

    public DolphinLocation Dolphin { get; } = dolphin;

    /// <summary>
    /// Whether the data folder can be moved. It can't while games are being imported or checked.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseFolder))]
    public partial bool CanMove { get; set; } = true;

    /// <summary>
    /// Whether a chosen folder is being checked, which can take long if its drive doesn't respond.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseFolder))]
    private partial bool IsChecking { get; set; }

    public bool CanChooseFolder => CanMove && !IsChecking;

    [RelayCommand]
    private async Task ChooseDolphinAsync() => await Dolphin.ChooseAsync();

    [RelayCommand]
    private void OpenDolphin() => Dolphin.Open();

    [RelayCommand]
    private void ExplainDolphinWindow() => showDialog(new MessageViewModel(Strings.DolphinWindowTitle, Strings.DolphinWindowMessage));

    [RelayCommand]
    private void ShowAbout() => showAbout();

    [RelayCommand]
    private void OpenLogs() => openFolder(Log.Folder);

    [RelayCommand]
    private void OpenDataFolder() => openFolder(DataFolder);

    /// <summary>
    /// Asks whether to move the data folder to the folder that the player chose, or says why that isn't possible.
    /// </summary>
    public async Task ChooseFolderAsync(string chosen)
    {
        IsChecking = true;
        try
        {
            (string folder, DataFolderProblem? problem, MoveProblem? moveProblem) = await Task.Run(() =>
            {
                string resolved = locator.Resolve(chosen);
                return (resolved, locator.Check(resolved), repository.CheckMove(resolved));
            });
            Toast? refusal = moveProblem switch
            {
                MoveProblem.SameFolder => new(Strings.MoveSameFolder, ToastKind.Info),
                MoveProblem.InsideItself => new(Strings.MoveInsideItself, ToastKind.Error),
                MoveProblem.HasGames => new(Strings.MoveHasGames, ToastKind.Error),
                MoveProblem.HasLinks => new(Strings.MoveHasLinks, ToastKind.Error),
                MoveProblem.HasOtherFiles => new(Strings.MoveHasOtherFiles, ToastKind.Error),
                _ => problem is DataFolderProblem.NotWritable ? new(Strings.OnboardingNotWritable, ToastKind.Error) : null,
            };
            showToast(refusal);
            if (refusal is null)
            {
                showDialog(new MessageViewModel(
                    Strings.MoveTitle,
                    string.Join("\n\n", new[] { folder, problem is DataFolderProblem.Synced ? Strings.OnboardingSynced : null }.OfType<string>()),
                    Strings.MoveConfirm,
                    async () => await MoveAsync(folder)));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't use \"{chosen}\" as the data folder.", exception);
            showToast(new(Strings.OnboardingNotWritable, ToastKind.Error));
        }
        finally
        {
            IsChecking = false;
        }
    }

    /// <summary>
    /// Moves the data folder, and makes the app start over with the new one.
    /// </summary>
    public async Task MoveAsync(string folder)
    {
        using MoveViewModel move = new();
        showDialog(move);
        Toast toast;
        try
        {
            Log.Info($"Moving the data folder to \"{folder}\".");
            MoveResult result = await repository.MoveAsync(
                folder, () => settings.Save(settings.Load() with { DataFolder = folder }), move.Transfer.Start(), move.CancellationToken);
            toast = result switch
            {
                Moved { HasLeftovers: true } => new(DisplayNames.Format(Strings.MoveLeftovers, DataFolder), ToastKind.Info) { IsImportant = true },
                Moved => new(Strings.MoveSucceeded, ToastKind.Success),
                MoveNeedsSpace space => new(DisplayNames.Format(Strings.ImportNotEnoughSpace, DisplayNames.FormatSize(space.MissingBytes)), ToastKind.Error),
            };
            if (result is Moved)
            {
                reopen(folder, toast);
                return;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Even an unexpected exception has to end here, because the dialog can't be closed in any other way.
            Log.Error($"Couldn't move the data folder to \"{folder}\".", exception);
            toast = new(DisplayNames.Format(Strings.MoveFailed, exception.Message), ToastKind.Error);
        }
        catch (OperationCanceledException)
        {
            toast = new(Strings.MoveCancelled, ToastKind.Info);
        }

        showDialog(null);
        showToast(toast);
    }
}
