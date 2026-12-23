namespace HeavyModManager.Core.Games;

/// <summary>
/// The outcome of <see cref="GameRepository.CheckAsync"/> or <see cref="GameRepository.VerifyAsync"/>.
/// </summary>
public closed record BaseCheckResult;

/// <summary>The base was checked, and everything that could be repaired was.</summary>
/// <param name="RecoveredFiles">Where the files that the player had changed in the base's folder are now.</param>
/// <param name="LostFiles">The disc paths of files whose contents are gone. The base can't be used until its disc is imported again.</param>
public sealed record Checked(IReadOnlyList<string> RecoveredFiles, IReadOnlyList<string> LostFiles) : BaseCheckResult;

/// <summary>
/// The base's whole folder is gone, so nothing was checked. The player may have meant to delete the base, or its folder can be restored.
/// </summary>
public sealed record FolderDeleted : BaseCheckResult;

/// <summary>The base's record can't be used.</summary>
/// <param name="Reason">What's wrong with the record.</param>
public sealed record Unreadable(UnreadableBaseReason Reason) : BaseCheckResult;
