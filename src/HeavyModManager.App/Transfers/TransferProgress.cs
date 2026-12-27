using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Transfers;

/// <summary>
/// How far an operation on a game's files has got, and how fast it's going.
/// </summary>
internal sealed partial class TransferProgress : ObservableObject
{
    /// <summary>
    /// How much is done, from 0 to 1, or <see langword="null"/> until that's known.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    public partial double? Fraction { get; private set; }

    public bool IsIndeterminate => Fraction is null;

    /// <summary>
    /// How fast it's going, or <see langword="null"/> while it's too early to tell.
    /// </summary>
    [ObservableProperty]
    public partial string? Speed { get; private set; }

    /// <summary>
    /// Starts measuring. Call it on the UI thread.
    /// </summary>
    /// <returns>What the operation reports to, from any thread.</returns>
    public IProgress<FileProgress> Start()
    {
        TransferSpeed speed = new(TimeProvider.System);
        return new Progress<FileProgress>(value =>
        {
            Fraction = value.TotalBytes is 0 ? 1 : (double)value.CompletedBytes / value.TotalBytes;
            Speed = speed.Update(value.CompletedBytes) is { } bytes ? DisplayNames.Format(Strings.JobSpeed, DisplayNames.FormatSize(bytes)) : null;
        });
    }
}
