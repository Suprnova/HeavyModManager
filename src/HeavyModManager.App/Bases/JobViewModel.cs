using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// Something that takes a while and can be cancelled, which may be waiting for others to finish.
/// </summary>
/// <param name="text">What it says about itself.</param>
internal abstract partial class JobViewModel(JobText text) : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource cancellation = new();

    public abstract string Name { get; }

    public JobText Text { get; } = text;

    /// <summary>
    /// Whether the player can see it. One that ends at once would only make the page flicker.
    /// </summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial bool IsRunning { get; private set; }

    /// <summary>
    /// What went wrong, or <see langword="null"/> if nothing has.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(CloseLabel))]
    public partial string? Error { get; private set; }

    public string Status => Error is not null ? Text.Failed : IsRunning ? Text.Running : Strings.JobWaiting;

    public string CloseLabel => Error is null ? Strings.JobCancel : Strings.JobDismiss;

    /// <summary>
    /// How much is done, from 0 to 1, or <see langword="null"/> until that's known.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    public partial double? Progress { get; private set; }

    public bool IsIndeterminate => Progress is null;

    /// <summary>
    /// How fast it's going, or <see langword="null"/> while it's too early to tell.
    /// </summary>
    [ObservableProperty]
    public partial string? Speed { get; private set; }

    /// <returns>What to tell the player about how it ended.</returns>
    /// <exception cref="OperationCanceledException"><see cref="Cancel"/> was called.</exception>
    /// <exception cref="IOException">A file can't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file isn't accessible.</exception>
    public async Task<Toast> RunAsync(BaseRepository repository)
    {
        IsRunning = true;
        TransferSpeed speed = new(TimeProvider.System);
        Progress<FileProgress> progress = new(value =>
        {
            Progress = value.TotalBytes is 0 ? 1 : (double)value.CompletedBytes / value.TotalBytes;
            Speed = speed.Update(value.CompletedBytes) is { } bytes ? DisplayNames.Format(Strings.JobSpeed, DisplayNames.FormatSize(bytes)) : null;
        });
        try
        {
            return await RunAsync(repository, progress, cancellation.Token);
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>
    /// Whether another job does the same thing.
    /// </summary>
    public abstract bool IsSame(JobViewModel other);

    /// <summary>
    /// Keeps it on the page with what went wrong.
    /// </summary>
    public void Fail(string error)
    {
        Error = error;
        IsShown = true;
    }

    public void Cancel() => cancellation.Cancel();

    public void Dispose() => cancellation.Dispose();

    protected abstract Task<Toast> RunAsync(BaseRepository repository, IProgress<FileProgress> progress, CancellationToken cancellationToken);
}

/// <summary>
/// What a kind of job says about itself. All but the first two and <paramref name="Cancelled"/> are formats.
/// </summary>
/// <param name="Running">Its status while it runs.</param>
/// <param name="Failed">Its status once it failed.</param>
/// <param name="FailedToast">Says that the named job failed.</param>
/// <param name="AlreadyQueued">Says that the named job is in the queue already.</param>
/// <param name="Cancelled">Says that it was cancelled.</param>
/// <param name="Exception">Says that it failed because of an error message.</param>
internal sealed record JobText(string Running, string Failed, string FailedToast, string AlreadyQueued, string Cancelled, string Exception);
