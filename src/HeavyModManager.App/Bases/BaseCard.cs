using HeavyModManager.App.Lang;
using HeavyModManager.Core.Bases;

namespace HeavyModManager.App.Bases;

/// <summary>
/// A base as the Bases page lists it.
/// </summary>
internal sealed class BaseCard
{
    /// <param name="value">The base.</param>
    /// <param name="isComplete">Whether all of its files are there.</param>
    public BaseCard(Base value, bool isComplete)
    {
        string game = DisplayNames.GetName(value.Disc.Game);
        string disc = DisplayNames.Format(Strings.BasesDetails,
            DisplayNames.GetName(value.Disc.Platform),
            DisplayNames.GetName(value.Disc.Region),
            DisplayNames.FormatSize(value.Manifest.Entries.Values.Sum(entry => entry.Size)));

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

    public string Id { get; }

    public string Name { get; }

    public string? Details { get; }

    /// <summary>
    /// Which file or folder it was imported from, so the player knows what to repair it with.
    /// </summary>
    public string? Source { get; }

    /// <summary>
    /// Why the base can't be read, or <see langword="null"/> if it can.
    /// </summary>
    public string? Problem { get; }

    public bool IsIncomplete { get; }

    /// <summary>
    /// Whether importing the same disc again would fix it.
    /// </summary>
    public bool CanRepair { get; }
}
