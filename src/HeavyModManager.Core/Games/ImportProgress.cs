namespace HeavyModManager.Core.Games;

/// <summary>
/// How far an import has got.
/// </summary>
/// <param name="CompletedBytes">The size of the files imported so far.</param>
/// <param name="TotalBytes">The size of every file on the disc.</param>
public readonly record struct ImportProgress(long CompletedBytes, long TotalBytes);
