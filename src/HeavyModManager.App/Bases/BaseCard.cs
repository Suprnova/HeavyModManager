using HeavyModManager.App.Lang;
using HeavyModManager.App.Launching;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// A base as the Bases page lists it.
/// </summary>
internal sealed class BaseCard
{
    /// <param name="value">The base.</param>
    /// <param name="isComplete">Whether all of its files are there.</param>
    /// <param name="ownBytes">The size of the files that only this base has, or <see langword="null"/> if that isn't known.</param>
    public BaseCard(Base value, bool isComplete, long? ownBytes)
    {
        string game = DisplayNames.GetName(value.Disc.Game);
        long bytes = value.Manifest.Entries.Values.Distinct().Sum(entry => entry.Size);
        string disc = DisplayNames.Format(Strings.BasesDetails,
            DisplayNames.GetName(value.Disc.Platform),
            DisplayNames.GetName(value.Disc.Region),
            DisplayNames.FormatSize(bytes));

        // Unrelated games have a few small files in common, which isn't worth mentioning.
        if (bytes - ownBytes is { } shared && shared > bytes / 100)
        {
            SharedSize = DisplayNames.FormatSize(shared);
            disc = DisplayNames.Format(Strings.BasesDetailsShared, disc, SharedSize);
        }

        FreedSize = ownBytes is { } freed ? DisplayNames.FormatSize(freed) : null;
        Game = new(value);
        CanPlay = isComplete;
        Id = value.Id;
        Name = value.Name;
        Details = Name.Contains(game, StringComparison.CurrentCultureIgnoreCase) ? disc : DisplayNames.Format(Strings.BasesDetailsWithGame, game, disc);
        Source = value.FileName is { } fileName ? DisplayNames.Format(Strings.BasesFileName, fileName) : null;
        IsIncomplete = !isComplete;
        CanRepair = IsIncomplete;
    }

    public BaseCard(UnreadableBase value)
    {
        Id = value.Id;
        Name = value.Id;
        Problem = DisplayNames.Explain(value.Reason);
        CanRepair = value.Reason is UnreadableBaseReason.Missing or UnreadableBaseReason.Damaged;
    }

    /// <summary>
    /// The base as something to play, or <see langword="null"/> if it can't be read.
    /// </summary>
    public GameCard? Game { get; }

    /// <summary>
    /// Whether all of its files are there to play it.
    /// </summary>
    public bool CanPlay { get; }

    public string Id { get; }

    public string Name { get; }

    public string? Details { get; }

    /// <summary>
    /// The size of the files that other bases have too, or <see langword="null"/> if that's next to nothing or isn't known.
    /// </summary>
    public string? SharedSize { get; }

    /// <summary>
    /// How much space removing it frees, or <see langword="null"/> if that isn't known.
    /// </summary>
    public string? FreedSize { get; }

    /// <summary>
    /// Which file or folder it was imported from, so the player knows what to repair it with.
    /// </summary>
    public string? Source { get; }

    public bool IsReadable => Problem is null;

    /// <summary>
    /// Why the base can't be read, or <see langword="null"/> if it can.
    /// </summary>
    public string? Problem { get; }

    public bool IsIncomplete { get; }

    /// <summary>
    /// Whether importing the same disc again would fix it.
    /// </summary>
    public bool CanRepair { get; }

    /// <summary>
    /// Says what a check of the base found and did.
    /// </summary>
    /// <returns>What to tell the player, or <see langword="null"/> if nothing was wrong.</returns>
    public Toast? DescribeProblem(BaseCheckResult result) => result switch
    {
        Checked { LostFiles.Count: > 0 } => new(DisplayNames.Format(Strings.CheckLostFiles, Name), ToastKind.Error),
        Checked { RecoveredFiles.Count: > 0 } => new(DisplayNames.Format(Strings.CheckRecoveredFiles, Name), ToastKind.Info) { IsImportant = true },
        Checked => null,
        FolderDeleted => new(DisplayNames.Format(Strings.CheckFolderDeleted, Name), ToastKind.Error),
        Unreadable unreadable => new(DisplayNames.Explain(unreadable.Reason), ToastKind.Error),
    };
}
