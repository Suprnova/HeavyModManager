using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using System.Collections.ObjectModel;

namespace HeavyModManager.App.Bases;

/// <summary>
/// Lists the imported games, and imports more.
/// </summary>
internal sealed partial class BasesViewModel(
    BaseRepository repository, string dataFolder, Action<Toast?> showToast, Action<DialogViewModel> showDialog) : ObservableObject
{
    private static readonly TimeSpan showDelay = TimeSpan.FromMilliseconds(300);

    private Task queue = Task.CompletedTask;
    private long? totalBytes;

    public string DataFolder { get; } = dataFolder;

    /// <summary>
    /// What <see cref="DataFolder"/> is, with the size of the games in it if that's known.
    /// </summary>
    public string DataFolderCaption => totalBytes is > 0 and { } bytes
        ? DisplayNames.Format(Strings.BasesDataFolderSize, DisplayNames.FormatSize(bytes))
        : Strings.BasesDataFolder;

    /// <summary>
    /// The bases, and after them the ones that can't be read, or <see langword="null"/> until the data folder has been read.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsEmptyCardShown))]
    public partial IReadOnlyList<BaseCard>? Bases { get; private set; }

    /// <summary>
    /// Whether the data folder was read and has no bases.
    /// </summary>
    public bool IsEmpty => Bases is [];

    /// <summary>
    /// Whether to say that there are no games, which an import is about to change.
    /// </summary>
    public bool IsEmptyCardShown => IsEmpty && !IsImporting;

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
    /// The imports that are running, waiting or failed, in the order they were added. They run one at a time.
    /// </summary>
    public ObservableCollection<ImportViewModel> Imports { get; } = [];

    /// <summary>
    /// Whether imports are running, except for one that has only just started.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmptyCardShown))]
    public partial bool IsImporting { get; private set; }

    public async Task LoadAsync()
    {
        try
        {
            (Bases, Owned, totalBytes) = await Task.Run(() =>
            {
                BaseCatalog catalog = repository.Load();
                BaseStorage? storage = catalog.MeasureStorage();
                BaseCard[] cards =
                [
                    .. catalog.Bases.Select(found => new BaseCard(found, repository.IsComplete(found), storage?.OwnBytes[found.Id])),
                    .. catalog.Unreadable.Select(found => new BaseCard(found)),
                ];
                return (cards, catalog.Bases.Select(found => (found.Disc.Game, found.Disc.Platform)).ToHashSet(), storage?.TotalBytes);
            });
            OnPropertyChanged(nameof(DataFolderCaption));
            LoadError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LoadError = DisplayNames.Format(Strings.BasesLoadFailed, exception.Message);
        }
    }

    /// <summary>
    /// Imports games after the ones that are already waiting. A file that's already in the queue isn't added again.
    /// </summary>
    /// <param name="sources">The paths of the disc images, or of the extracted folders.</param>
    /// <param name="repairs">The base the player wants to repair with them, if any.</param>
    /// <returns>A task that completes when every import is done.</returns>
    public Task ImportAsync(IEnumerable<string> sources, BaseCard? repairs = null)
    {
        showToast(null);
        foreach (string source in sources)
            Enqueue(source, repairs);

        return queue.IsCompleted ? queue = RunQueueAsync() : queue;
    }

    private void Enqueue(string source, BaseCard? repairs)
    {
        if (Imports.FirstOrDefault(other => other.IsFrom(source)) is { } same)
        {
            if (same.Error is null)
            {
                showToast(new(DisplayNames.Format(Strings.ImportAlreadyQueued, same.Name), ToastKind.Info));
                return;
            }

            Imports.Remove(same);
        }

        Imports.Add(new(source, repairs) { IsShown = Imports.Count > 0 });
    }

    /// <summary>
    /// Stops an import, or takes it off the page if it isn't running.
    /// </summary>
    [RelayCommand]
    private void CloseImport(ImportViewModel import)
    {
        if (import.IsRunning)
        {
            import.Cancel();
            return;
        }

        Imports.Remove(import);
        import.Dispose();
    }

    private async Task RunQueueAsync()
    {
        bool isBatch = false;
        try
        {
            while (Imports.FirstOrDefault(import => import.Error is null) is { } next)
            {
                Toast outcome = await RunAsync(next);
                isBatch |= Imports.Count > 1;

                // The player may have left a batch to itself, so what went wrong stays on the page.
                if (outcome.IsError && isBatch)
                {
                    next.Fail(outcome.Text);
                    outcome = new(DisplayNames.Format(Strings.ImportNotDoneFile, next.Name), ToastKind.Error);
                }
                else
                {
                    Imports.Remove(next);
                }

                next.Dispose();
                showToast(outcome);
            }
        }
        finally
        {
            IsImporting = false;
        }
    }

    private async Task<Toast> RunAsync(ImportViewModel import)
    {
        try
        {
            Task<ImportResult> running = import.RunAsync(repository);
            await Task.WhenAny(running, Task.Delay(showDelay, CancellationToken.None));
            if (!running.IsCompleted)
                import.IsShown = IsImporting = true;

            ImportResult result = await running;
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
    private void Rename(BaseCard card) =>
        showDialog(new RenameViewModel(
            card.Name,
            [.. Bases!.Where(other => other.Id != card.Id).Select(other => other.Name)],
            async name => await RenameAsync(card, name)));

    private async Task RenameAsync(BaseCard card, string name)
    {
        string? error;
        try
        {
            error = await repository.RenameAsync(card.Id, name) switch
            {
                Renamed => null,
                NameTaken => Strings.RenameBaseTaken,
                NotRenamed notRenamed => DisplayNames.Explain(notRenamed.Reason),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = exception.Message;
        }

        await LoadAsync();
        showToast(error is null ? null : new(DisplayNames.Format(Strings.RenameBaseFailed, card.Name, error), ToastKind.Error));
    }

    [RelayCommand]
    private void Remove(BaseCard card) =>
        showDialog(new MessageViewModel(
            DisplayNames.Format(Strings.RemoveBaseTitle, card.Name),
            string.Join("\n\n", new[]
            {
                card.Source,
                Strings.RemoveBaseDescription,
                card switch
                {
                    { FreedSize: { } freed, SharedSize: { } shared } => DisplayNames.Format(Strings.RemoveBaseFreesShared, freed, shared),
                    { FreedSize: { } freed } => DisplayNames.Format(Strings.RemoveBaseFrees, freed),
                    _ => null,
                },
            }.OfType<string>()),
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
        Imported imported when repairs is not null && repairs.Id != imported.Base.Id => new(DisplayNames.Format(Strings.ImportNotTheRepair, repairs.Name), ToastKind.Info),
        Imported imported => new(DisplayNames.Format(Strings.ImportSucceeded, imported.Base.Name), ToastKind.Success),
        Repaired repaired => new(DisplayNames.Format(Strings.ImportRepaired, repaired.Base.Name), ToastKind.Success),
        AlreadyImported existing => new(DisplayNames.Format(Strings.ImportAlreadyImported, existing.Base.Name), ToastKind.Info),
        UnsupportedFormat => new(Strings.ImportUnsupportedFormat, ToastKind.Error),
        NotAGame => new(Strings.ImportNotAGame, ToastKind.Error),
        Damaged => new(Strings.ImportDamaged, ToastKind.Error),
        NewerFormat => new(Strings.ImportNewerFormat, ToastKind.Error),
        NotEnoughSpace space => new(DisplayNames.Format(Strings.ImportNotEnoughSpace, DisplayNames.FormatSize(space.MissingBytes)), ToastKind.Error),
    };
}
