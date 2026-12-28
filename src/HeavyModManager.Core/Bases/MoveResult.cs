namespace HeavyModManager.Core.Bases;

/// <summary>
/// The outcome of <see cref="BaseRepository.MoveAsync"/>.
/// </summary>
public closed record MoveResult;

/// <summary>The data folder was moved.</summary>
/// <param name="HasLeftovers">Whether something is left in the old folder's own subfolders, because it's in use or is a link.</param>
public sealed record Moved(bool HasLeftovers) : MoveResult;

/// <summary>The new folder's drive doesn't have room, so nothing was moved.</summary>
/// <param name="MissingBytes">How much more free space is needed.</param>
public sealed record MoveNeedsSpace(long MissingBytes) : MoveResult;

/// <summary>
/// Why the data folder can't be moved to a folder.
/// </summary>
public enum MoveProblem
{
    /// <summary>It's the current data folder.</summary>
    SameFolder,

    /// <summary>It's inside the current data folder.</summary>
    InsideItself,

    /// <summary>It's a data folder that already has games in it.</summary>
    HasGames,

    /// <summary>One of the app's folders, in the current data folder or in this one, is a link. Moving through it could overwrite or delete files elsewhere.</summary>
    HasLinks,

    /// <summary>It has saves or recovered files that the move would replace with different ones.</summary>
    HasOtherFiles,
}
