using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Emulators;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Emulators;
using HeavyModManager.Core.Emulators.Dolphin;
using HeavyModManager.Core.Launching;

namespace HeavyModManager.App.Launching;

/// <summary>
/// Starts games, and explains what went wrong if one can't be started.
/// </summary>
/// <param name="dataFolder">The data folder.</param>
/// <param name="launch">Starts a game in an emulator.</param>
/// <param name="dolphin">Where Dolphin is.</param>
/// <param name="showToast">Shows a message.</param>
/// <param name="showDialog">Shows a dialog.</param>
/// <param name="showBases">Goes to the page for importing and repairing games.</param>
/// <param name="showSettings">Goes to the Settings page.</param>
/// <param name="openLogs">Opens the folder with the logs.</param>
internal sealed partial class GamePlayer(
    string dataFolder,
    Func<GameSetup, IEmulator, Task<LaunchResult>> launch,
    DolphinLocation dolphin,
    Action<Toast?> showToast,
    Action<DialogViewModel> showDialog,
    Action showBases,
    Action showSettings,
    Action openLogs) : ObservableObject
{
    private static readonly DialogLink dolphinDownload = new(Strings.GetDolphin, new("https://dolphin-emu.org/download/"));

    /// <summary>
    /// Whether games can be started. The data folder is locked while games are being imported or checked, so they would only wait for it.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand))]
    public partial bool CanPlay { get; set; } = true;

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync(GameCard card)
    {
        showToast(null);
        if (dolphin.Path is not { } path)
        {
            showDialog(new MessageViewModel(Strings.WhereIsDolphinTitle, Strings.WhereIsDolphinMessage, Strings.ChooseDolphin, () => ChooseDolphinAndPlay(card))
            {
                Link = dolphinDownload,
            });
            return;
        }

        card.IsStarting = true;
        try
        {
            Log.Info($"Starting {card.Game.Id}.");
            // Looks for Dolphin's folders, which can take long if they're on a drive that doesn't respond.
            DolphinEmulator emulator = await Task.Run(() => new DolphinEmulator(path) { ShowsMainWindow = dolphin.ShowsMainWindow });
            Report(await launch(GameSetup.FromBase(card.Game), emulator), card, path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Couldn't start {card.Game.Id}.", exception);
            showToast(new(DisplayNames.Format(Strings.PlayFailed, card.Name, exception.Message), ToastKind.Error));
        }
        finally
        {
            card.IsStarting = false;
        }
    }

    private void Report(LaunchResult result, GameCard card, string dolphinPath)
    {
        switch (result)
        {
            case Launched launched:
                if (launched.Warnings.Contains(LaunchWarning.SavesNotSeparate))
                    showToast(new(DisplayNames.Format(Strings.PlaySavesNotSeparate, card.Name), ToastKind.Info) { IsImportant = true });
                break;
            case AlreadyRunning:
                showToast(new(DisplayNames.Format(Strings.PlayAlreadyRunning, card.Name), ToastKind.Info));
                break;
            case FilesMissing:
                showDialog(new MessageViewModel(
                    DisplayNames.Format(Strings.PlayRepairTitle, card.Name), Strings.PlayRepairMessage, Strings.MissingGameConfirm, showBases));
                break;
            case LaunchRefused(var problem):
                showDialog(Explain(problem, card, dolphinPath));
                break;
        }
    }

    private MessageViewModel Explain(LaunchProblem problem, GameCard card, string dolphinPath) => problem switch
    {
        LaunchProblem.EmulatorMissing => new(Strings.DolphinMissingTitle, Strings.DolphinMissingMessage, Strings.ChooseDolphin, () => ChooseDolphinAndPlay(card))
        {
            Path = dolphinPath,
        },
        LaunchProblem.EmulatorNotStarted => new(Strings.DolphinNotStartedTitle, Strings.DolphinNotStartedMessage, Strings.OpenLogs, openLogs, Strings.DialogClose),
        LaunchProblem.UnsupportedSavesPath => new(Strings.IllegalFolderTitle, Strings.IllegalFolderMessage, Strings.PlayGoToSettings, showSettings)
        {
            Path = dataFolder,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };

    private async void ChooseDolphinAndPlay(GameCard card)
    {
        if (await dolphin.ChooseAsync())
            await PlayCommand.ExecuteAsync(card);
    }
}
