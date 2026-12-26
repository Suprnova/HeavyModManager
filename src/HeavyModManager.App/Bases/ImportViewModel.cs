using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// The import of one disc image or extracted folder, which may be waiting for others to finish.
/// </summary>
/// <param name="source">The path of the image or folder.</param>
/// <param name="repairs">The base the player wants to repair with it, if any.</param>
internal sealed partial class ImportViewModel(string source, BaseCard? repairs) : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource cancellation = new();
    private readonly string path = Normalize(source);

    public string Name => Path.GetFileName(path);

    public BaseCard? Repairs { get; } = repairs;

    /// <summary>
    /// Whether the player can see it. One that's refused at once would only make the page flicker.
    /// </summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status))]
    public partial bool IsRunning { get; private set; }

    /// <summary>
    /// Why it failed, or <see langword="null"/> if it hasn't.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(CloseLabel))]
    public partial string? Error { get; private set; }

    public string Status => Error is not null ? Strings.ImportNotDone : IsRunning ? Strings.ImportRunning : Strings.ImportWaiting;

    public string CloseLabel => Error is null ? Strings.ImportCancel : Strings.ImportDismiss;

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

    /// <inheritdoc cref="BaseRepository.ImportAsync"/>
    /// <exception cref="OperationCanceledException"><see cref="Cancel"/> was called.</exception>
    public async Task<ImportResult> RunAsync(BaseRepository repository)
    {
        IsRunning = true;
        TransferSpeed speed = new(TimeProvider.System);
        Progress<FileProgress> progress = new(value =>
        {
            Progress = value.TotalBytes is 0 ? 1 : (double)value.CompletedBytes / value.TotalBytes;
            Speed = speed.Update(value.CompletedBytes) is { } bytes ? DisplayNames.Format(Strings.ImportSpeed, DisplayNames.FormatSize(bytes)) : null;
        });
        try
        {
            return await repository.ImportAsync(path, progress, cancellation.Token);
        }
        finally
        {
            IsRunning = false;
        }
    }

    public bool IsFrom(string source) =>
        string.Equals(path, Normalize(source), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Keeps it on the page with the reason it failed.
    /// </summary>
    public void Fail(string error)
    {
        Error = error;
        IsShown = true;
    }

    public void Cancel() => cancellation.Cancel();

    public void Dispose() => cancellation.Dispose();

    private static string Normalize(string source) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
}
