namespace HeavyModManager.Core.Bases;

/// <summary>
/// The outcome of <see cref="BaseRepository.RenameAsync"/>.
/// </summary>
public closed record RenameResult;

/// <summary>The base has its new name.</summary>
/// <param name="Base">The renamed base.</param>
public sealed record Renamed(Base Base) : RenameResult;

/// <summary>Another base has the name, so nothing was changed.</summary>
public sealed record NameTaken : RenameResult;

/// <summary>The base's record can't be used, so nothing was changed.</summary>
/// <param name="Reason">What's wrong with the record.</param>
public sealed record NotRenamed(UnreadableBaseReason Reason) : RenameResult;
