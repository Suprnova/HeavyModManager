namespace HeavyModManager.Core.Bases;

/// <summary>
/// Every base in a data folder, as read by <see cref="BaseRepository.Load"/>.
/// </summary>
/// <param name="Bases">The bases that can be used, sorted by ID.</param>
/// <param name="Unreadable">The bases that can't. While there are any, no stored files are deleted, because these bases could need them.</param>
public sealed record BaseCatalog(IReadOnlyList<Base> Bases, IReadOnlyList<UnreadableBase> Unreadable);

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
