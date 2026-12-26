using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// The import of one disc image or extracted folder.
/// </summary>
/// <param name="source">The path of the image or folder.</param>
/// <param name="repairs">The base the player wants to repair with it, if any.</param>
internal sealed partial class ImportViewModel(string source, BaseCard? repairs = null) : ObservableObject, IDisposable
{
    private static readonly TimeSpan showDelay = TimeSpan.FromMilliseconds(300);

    private readonly CancellationTokenSource cancellation = new();

    public string Name { get; } = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));

    public BaseCard? Repairs { get; } = repairs;

    /// <summary>
    /// How much is done, from 0 to 1, or <see langword="null"/> while it waits to start.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting))]
    public partial double? Progress { get; private set; }

    /// <summary>
    /// How fast it's going, or <see langword="null"/> while it's too early to tell.
    /// </summary>
    [ObservableProperty]
    public partial string? Speed { get; private set; }

    /// <summary>
    /// Whether it has been going long enough to show. A file that's refused at once would only make the page flicker.
    /// </summary>
    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    public bool IsWaiting => Progress is null;

    /// <inheritdoc cref="BaseRepository.ImportAsync"/>
    /// <exception cref="OperationCanceledException"><see cref="Cancel"/> was called.</exception>
    public async Task<ImportResult> RunAsync(BaseRepository repository)
    {
        TransferSpeed speed = new(TimeProvider.System);
        Progress<FileProgress> progress = new(value =>
        {
            Progress = value.TotalBytes is 0 ? 1 : (double)value.CompletedBytes / value.TotalBytes;
            Speed = speed.Update(value.CompletedBytes) is { } bytes ? DisplayNames.Format(Strings.ImportSpeed, DisplayNames.FormatSize(bytes)) : null;
        });
        Task<ImportResult> import = repository.ImportAsync(source, progress, cancellation.Token);
        await Task.WhenAny(import, Task.Delay(showDelay, CancellationToken.None));
        IsShown = !import.IsCompleted;
        return await import;
    }

    public void Cancel() => cancellation.Cancel();

    public void Dispose() => cancellation.Dispose();
}
