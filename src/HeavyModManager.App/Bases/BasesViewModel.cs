using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;

namespace HeavyModManager.App.Bases;

/// <summary>
/// Lists the imported games, and imports more.
/// </summary>
internal sealed partial class BasesViewModel(
    BaseRepository repository, string dataFolder, Action<Toast?> showToast, Action<DialogViewModel> showDialog) : ObservableObject
{
    public string DataFolder { get; } = dataFolder;

    /// <summary>
    /// The bases, and after them the ones that can't be read, or <see langword="null"/> until the data folder has been read.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<BaseCard>? Bases { get; private set; }

    /// <summary>
    /// Whether the data folder was read and has no bases.
    /// </summary>
    public bool IsEmpty => Bases is [];

    /// <summary>
    /// The games there are bases for, and their platforms, or <see langword="null"/> until the data folder has been read.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlySet<(Game Game, Platform Platform)>? Owned { get; private set; }

    /// <summary>
    /// Why the bases can't be listed, or <see langword="null"/> if they can.
    /// </summary>
    [ObservableProperty]
    public partial string? LoadError { get; private set; }

    /// <summary>
    /// The import that's running, or <see langword="null"/> if there is none.
    /// </summary>
    [ObservableProperty]
    public partial ImportViewModel? Import { get; private set; }

    public async Task LoadAsync()
    {
        try
        {
            (Bases, Owned) = await Task.Run(() =>
            {
                BaseCatalog catalog = repository.Load();
                BaseCard[] cards =
                [
                    .. catalog.Bases.Select(found => new BaseCard(found, repository.IsComplete(found))),
                    .. catalog.Unreadable.Select(found => new BaseCard(found)),
                ];
                return (cards, catalog.Bases.Select(found => (found.Disc.Game, found.Disc.Platform)).ToHashSet());
            });
            LoadError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LoadError = DisplayNames.Format(Strings.BasesLoadFailed, exception.Message);
        }
    }

    /// <summary>
    /// Imports a game, unless another import is running.
    /// </summary>
    /// <param name="source">The path of the disc image, or of the extracted folder.</param>
    /// <param name="repairs">The base the player wants to repair with it, if any.</param>
    public async Task ImportAsync(string source, BaseCard? repairs = null)
    {
        if (Import is not null)
            return;

        showToast(null);
        using ImportViewModel import = Import = new(source, repairs);
        Toast outcome = await RunAsync(import);
        Import = null;
        showToast(outcome);
    }

    [RelayCommand]
    private void CancelImport() => Import?.Cancel();

    private async Task<Toast> RunAsync(ImportViewModel import)
    {
        try
        {
            ImportResult result = await import.RunAsync(repository);
            await LoadAsync();
            return Describe(result, import.Repairs);
        }
        catch (OperationCanceledException)
        {
            return new(Strings.ImportCancelled, ToastKind.Info);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new(DisplayNames.Format(Strings.ImportFailed, exception.Message), ToastKind.Error);
        }
    }

    [RelayCommand]
    private void Remove(BaseCard card) =>
        showDialog(new MessageViewModel(
            DisplayNames.Format(Strings.RemoveBaseTitle, card.Name),
            card.Source is null ? Strings.RemoveBaseDescription : $"{card.Source}\n\n{Strings.RemoveBaseDescription}",
            Strings.BasesRemove,
            () => DeleteCommand.Execute(card)));

    [RelayCommand]
    private async Task DeleteAsync(BaseCard card)
    {
        Toast toast;
        try
        {
            await repository.DeleteAsync(card.Id);
            toast = new(DisplayNames.Format(Strings.RemoveBaseSucceeded, card.Name), ToastKind.Success);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            toast = new(DisplayNames.Format(Strings.RemoveBaseFailed, card.Name, exception.Message), ToastKind.Error);
        }

        await LoadAsync();
        showToast(toast);
    }

    private static Toast Describe(ImportResult result, BaseCard? repairs) => result switch
    {
        Imported imported when repairs is not null && repairs.Id != imported.Base.Id => new(DisplayNames.Format(Strings.ImportNotTheRepair, repairs.Name), ToastKind.Error),
        Imported imported => new(DisplayNames.Format(Strings.ImportSucceeded, GetName(imported.Base)), ToastKind.Success),
        Repaired repaired => new(DisplayNames.Format(Strings.ImportRepaired, GetName(repaired.Base)), ToastKind.Success),
        AlreadyImported existing => new(DisplayNames.Format(Strings.ImportAlreadyImported, GetName(existing.Base)), ToastKind.Info),
        UnsupportedFormat => new(Strings.ImportUnsupportedFormat, ToastKind.Error),
        NotAGame => new(Strings.ImportNotAGame, ToastKind.Error),
        Damaged => new(Strings.ImportDamaged, ToastKind.Error),
        NewerFormat => new(Strings.ImportNewerFormat, ToastKind.Error),
        NotEnoughSpace space => new(DisplayNames.Format(Strings.ImportNotEnoughSpace, DisplayNames.FormatSize(space.MissingBytes)), ToastKind.Error),
    };

    private static string GetName(Base value) => value.Name ?? DisplayNames.GetName(value.Disc.Game);
}
