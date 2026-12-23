namespace HeavyModManager.Core.Discs;

/// <summary>
/// A file on a disc.
/// </summary>
/// <param name="Path">
/// The path, with <c>/</c> between its names. It's exactly what the disc says, so check it before using it as a file name.
/// </param>
/// <param name="Size">The size in bytes.</param>
/// <param name="OpenRead">Opens the contents as a forward-only stream, which must be read before the disc is disposed.</param>
public sealed record DiscFile(string Path, long Size, Func<Stream> OpenRead);
