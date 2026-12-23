using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Discs;

/// <summary>
/// A file on a disc.
/// </summary>
public sealed class DiscFile
{
    private readonly Func<Stream> open;

    /// <summary>
    /// Creates a file, checking its path.
    /// </summary>
    /// <param name="path">The path, with <c>/</c> between its names.</param>
    /// <param name="size">The size in bytes.</param>
    /// <param name="open">Opens the contents.</param>
    /// <exception cref="InvalidDataException"><paramref name="path"/> isn't a valid <see cref="PortablePath"/>.</exception>
    internal DiscFile(string path, long size, Func<Stream> open)
    {
        PortablePath.ThrowIfInvalid(path);

        Path = path;
        Size = size;
        this.open = open;
    }

    /// <summary>
    /// Gets the path, which is a valid <see cref="PortablePath"/>.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the size in bytes.
    /// </summary>
    public long Size { get; }

    /// <summary>
    /// Opens the contents.
    /// </summary>
    /// <returns>A forward-only stream of <see cref="Size"/> bytes, which must be read before the disc is disposed.</returns>
    public Stream OpenRead() => open();
}
