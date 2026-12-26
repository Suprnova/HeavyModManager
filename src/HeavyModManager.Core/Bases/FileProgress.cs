namespace HeavyModManager.Core.Bases;

/// <summary>
/// How far an operation on a game's files has got.
/// </summary>
/// <param name="CompletedBytes">The size of the files that are done.</param>
/// <param name="TotalBytes">The size of every file.</param>
public readonly record struct FileProgress(long CompletedBytes, long TotalBytes);
