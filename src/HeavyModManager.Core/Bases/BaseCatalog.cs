namespace HeavyModManager.Core.Bases;

/// <summary>
/// Every base in a data folder, as read by <see cref="BaseRepository.Load"/>.
/// </summary>
/// <param name="Bases">The bases that can be used, sorted by ID.</param>
/// <param name="Unreadable">The bases that can't. While there are any, no stored files are deleted, because these bases could need them.</param>
public sealed record BaseCatalog(IReadOnlyList<Base> Bases, IReadOnlyList<UnreadableBase> Unreadable)
{
    /// <summary>
    /// Works out how much space the bases' stored files take up. Files with the same contents are stored once, even across bases.
    /// </summary>
    /// <returns>The sizes, or <see langword="null"/> if a base is unreadable, because it isn't known which files that one shares.</returns>
    public BaseStorage? MeasureStorage()
    {
        if (Unreadable.Count > 0)
            return null;

        var objects = Bases
            .SelectMany(found => found.Manifest.Entries.Values.Distinct().Select(entry => (found.Id, Entry: entry)))
            .GroupBy(use => use.Entry, use => use.Id)
            .ToArray();
        ILookup<string, long> own = objects.Where(users => users.Count() is 1).ToLookup(users => users.Single(), users => users.Key.Size);
        return new(objects.Sum(users => users.Key.Size), Bases.ToDictionary(found => found.Id, found => own[found.Id].Sum()));
    }
}

/// <summary>
/// How much space bases take up in the store.
/// </summary>
/// <param name="TotalBytes">The size of all the bases together.</param>
/// <param name="OwnBytes">The size of the files that only this base has, by the base's ID. Deleting the base frees this much.</param>
public sealed record BaseStorage(long TotalBytes, IReadOnlyDictionary<string, long> OwnBytes);

/// <summary>
/// A base whose record can't be used.
/// </summary>
/// <param name="Id">The base's ID, or the name of its record if that isn't an ID.</param>
/// <param name="Reason">What's wrong with the record.</param>
public sealed record UnreadableBase(string Id, UnreadableBaseReason Reason);

/// <summary>
/// Why a base's record can't be used.
/// </summary>
public enum UnreadableBaseReason
{
    /// <summary>The base has a folder but no record. Importing its disc again restores it.</summary>
    Missing,

    /// <summary>The record's contents are damaged. Importing the base's disc again restores it.</summary>
    Damaged,

    /// <summary>A newer version of the app wrote the record.</summary>
    NewerFormat,

    /// <summary>The record's file couldn't be opened or read, which may be temporary.</summary>
    ReadFailed,
}
