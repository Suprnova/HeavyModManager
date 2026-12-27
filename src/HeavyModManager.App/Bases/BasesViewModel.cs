using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Launching;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Games;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace HeavyModManager.App.Bases;

/// <summary>
/// Lists the imported games, and imports more.
/// </summary>
internal sealed partial class BasesViewModel(
    BaseRepository repository, string dataFolder, Action<Toast?> showToast, Action<DialogViewModel> showDialog, Action<string> openFolder, GamePlayer player) : ObservableObject
{
    private static readonly TimeSpan showDelay = TimeSpan.FromMilliseconds(300);

    private Task queue = Task.CompletedTask;
    private long? totalBytes;

    public string DataFolder { get; } = dataFolder;

    public GamePlayer Player { get; } = player;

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
    public bool IsEmptyCardShown => IsEmpty && !IsBusy;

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
    /// The jobs that are running, waiting or failed, in the order they were added. They run one at a time.
    /// </summary>
    public ObservableCollection<JobViewModel> Jobs { get; } = [];

    /// <summary>
    /// Whether jobs are running, except for one that has only just started.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmptyCardShown))]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(RenameCommand), nameof(RemoveCommand))]
    public partial bool IsBusy { get; private set; }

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
            Log.Error("Couldn't list the bases.", exception);
            LoadError = DisplayNames.Format(Strings.BasesLoadFailed, exception.Message);
        }
    }

    /// <summary>
    /// Says which bases need repair.
    /// </summary>
    /// <returns>What to tell the player, or <see langword="null"/> if none do.</returns>
    public Toast? DescribeDamage() => Bases?.Where(card => card.CanRepair).ToArray() switch
    {
        null or [] => null,
        [var card] => new(DisplayNames.Format(Strings.BasesNeedRepairOne, card.Name), ToastKind.Error),
        { Length: var count } => new(DisplayNames.Format(Strings.BasesNeedRepairMany, count), ToastKind.Error),
    };

    /// <summary>
    /// Imports games, or repairs one, after the jobs that are already waiting. A file that's already in the queue isn't added again.
    /// </summary>
    /// <param name="sources">The paths of the disc images, or of the extracted folders.</param>
    /// <param name="repairs">The base to repair with them, or <see langword="null"/> to import them.</param>
    /// <returns>A task that completes when every job is done.</returns>
    public Task ImportAsync(IEnumerable<string> sources, BaseCard? repairs = null)
    {
        showToast(null);
        foreach (string source in sources)
            Enqueue(new ImportViewModel(source, repairs));

        return StartQueueAsync();
    }

    /// <summary>
    /// Checks every file of a base after the jobs that are already waiting.
    /// </summary>
    /// <returns>A task that completes when every job is done.</returns>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public Task VerifyAsync(BaseCard card)
    {
        showToast(null);
        Enqueue(new VerifyViewModel(card));
        return StartQueueAsync();
    }

    private void Enqueue(JobViewModel job)
    {
        if (Jobs.FirstOrDefault(job.IsSame) is { } same)
        {
            if (same.Error is null)
            {
                showToast(new(DisplayNames.Format(same.Text.AlreadyQueued, same.Name), ToastKind.Info));
                job.Dispose();
                return;
            }

            Jobs.Remove(same);
        }

        job.IsShown = Jobs.Count > 0;
        Jobs.Add(job);
    }

    /// <summary>
    /// Stops a job, or takes it off the page if it isn't running.
    /// </summary>
    [RelayCommand]
    private void CloseJob(JobViewModel job)
    {
        if (job.IsRunning)
        {
            job.Cancel();
            return;
        }

        Jobs.Remove(job);
        job.Dispose();
    }

    private Task StartQueueAsync() => queue.IsCompleted ? queue = RunQueueAsync() : queue;

    private async Task RunQueueAsync()
    {
        bool isBatch = false;
        try
        {
            while (Jobs.FirstOrDefault(job => job.Error is null) is { } next)
            {
                Toast outcome = await RunAsync(next);
                isBatch |= Jobs.Count > 1;

                // The player may have left a batch to itself, so what went wrong stays on the page.
                if (outcome.IsError && isBatch)
                {
                    // The toast won't say why.
                    Log.Info($"\"{next.Name}\" failed: {outcome.Text}");
                    next.Fail(outcome.Text);
                    outcome = new(DisplayNames.Format(next.Text.FailedToast, next.Name), ToastKind.Error);
                }
                else
                {
                    Jobs.Remove(next);
                }

                next.Dispose();
                showToast(outcome);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<Toast> RunAsync(JobViewModel job)
    {
        try
        {
            Log.Info($"{job.GetType().Name} started for \"{job.Name}\".");
            Task<Toast> running = job.RunAsync(repository);
            await Task.WhenAny(running, Task.Delay(showDelay, CancellationToken.None));
            if (!running.IsCompleted)
                job.IsShown = IsBusy = true;

            Toast outcome = await running;
            await LoadAsync();
            return outcome;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Any other job can still work, so not even an unexpected exception stops the queue.
            Log.Error($"{job.GetType().Name} failed for \"{job.Name}\".", exception);
            return new(DisplayNames.Format(job.Text.Exception, exception.Message), ToastKind.Error);
        }
        catch (OperationCanceledException)
        {
            return new(job.Text.Cancelled, ToastKind.Info);
        }
    }

    // The data folder is locked during a job, so these would only wait for it.
    private bool CanChange() => !IsBusy;

    /// <summary>
    /// Shows a base's files, after making sure that they're the real ones.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task OpenFolderAsync(BaseCard card)
    {
        Toast? toast;
        try
        {
            toast = card.DescribeProblem(await repository.CheckAsync(card.Id, restoreFolder: true));
            string folder = repository.GetFolderPath(card.Id);
            if (toast is not { IsError: true })
            {
                if (Directory.Exists(folder))
                    openFolder(folder);
                else
                    toast = new(Strings.OpenFolderUnsupported, ToastKind.Info);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            Log.Error($"Couldn't open the folder of base {card.Id}.", exception);
            toast = new(DisplayNames.Format(Strings.OpenFolderFailed, exception.Message), ToastKind.Error);
        }

        await LoadAsync();
        showToast(toast);
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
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
            Log.Error($"Couldn't rename base {card.Id}.", exception);
            error = exception.Message;
        }

        await LoadAsync();
        showToast(error is null ? null : new(DisplayNames.Format(Strings.RenameBaseFailed, card.Name, error), ToastKind.Error));
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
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
            Log.Error($"Couldn't remove base {card.Id}.", exception);
            toast = new(DisplayNames.Format(Strings.RemoveBaseFailed, card.Name, exception.Message), ToastKind.Error);
        }

        await LoadAsync();
        showToast(toast);
    }
}
