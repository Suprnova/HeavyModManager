namespace HeavyModManager.Core.Bases;

/// <summary>
/// The outcome of <see cref="BaseRepository.ImportAsync"/> or <see cref="BaseRepository.RepairAsync"/>.
/// </summary>
public closed record ImportResult;

/// <summary>The game was imported.</summary>
/// <param name="Base">The new base.</param>
public sealed record Imported(Base Base) : ImportResult;

/// <summary>A base with exactly the same files exists, and nothing was missing from it.</summary>
/// <param name="Base">The existing base.</param>
public sealed record AlreadyImported(Base Base) : ImportResult;

/// <summary>A base with exactly the same files exists. It had lost files or its record, which have been restored.</summary>
/// <param name="Base">The repaired base.</param>
public sealed record Repaired(Base Base) : ImportResult;

/// <summary>The file or folder isn't in a format that can be imported.</summary>
public sealed record UnsupportedFormat : ImportResult;

/// <summary>The folder is in the data folder, so it's the app's own copy of a game.</summary>
public sealed record OwnFolder : ImportResult;

/// <summary>The disc doesn't have the files that the base to repair has lost.</summary>
public sealed record WrongDisc : ImportResult;

/// <summary>The disc isn't one of the games that mods can target.</summary>
public sealed record NotAGame : ImportResult;

/// <summary>The disc is damaged, incomplete, or has contents that aren't safe to import.</summary>
public sealed record Damaged : ImportResult;

/// <summary>The base exists, but a newer version of the app wrote its record, so it was left alone.</summary>
public sealed record NewerFormat : ImportResult;

/// <summary>The data folder's drive doesn't have room for the disc's files.</summary>
/// <param name="MissingBytes">How much more free space is needed.</param>
public sealed record NotEnoughSpace(long MissingBytes) : ImportResult;
