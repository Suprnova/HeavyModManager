using HeavyModManager.Core.Games;

namespace HeavyModManager.Core.Discs;

/// <summary>
/// A folder that a GameCube disc was extracted into, with its system files in <c>sys/</c> and the game's own in <c>files/</c>.
/// </summary>
public sealed class FolderDisc : IDisc
{
    private static readonly string[] discFolders = ["sys", "files"];

    private FolderDisc(string folder)
    {
        FileInfo boot = new(Path.Combine(folder, "sys", "boot.bin"));
        Id = GameCubeHeader.ReadId(boot is { Exists: true, Length: GameCubeHeader.BootSize } ? File.ReadAllBytes(boot.FullName) : []);
        Files =
        [
            .. discFolders
                .SelectMany(name => EnumerateFiles(new(Path.Combine(folder, name))))
                .Select(file => CreateFile(Path.GetRelativePath(folder, file.FullName).Replace(Path.DirectorySeparatorChar, '/'), file)),
        ];
    }

    /// <inheritdoc/>
    public DiscId Id { get; }

    /// <inheritdoc/>
    public IReadOnlyList<DiscFile> Files { get; }

    /// <summary>
    /// Opens a folder and lists its files.
    /// </summary>
    /// <param name="path">The path of the folder that holds <c>sys/</c> and <c>files/</c>.</param>
    /// <returns>The disc.</returns>
    /// <exception cref="InvalidDataException">The folder isn't a GameCube disc, contains a link, or has an incomplete executable.</exception>
    /// <exception cref="IOException">A file can't be read, or <c>files/</c> is missing.</exception>
    public static FolderDisc Open(string path) => new(path);

    /// <summary>
    /// Does nothing, because a folder isn't kept open.
    /// </summary>
    public void Dispose()
    {
    }

    // A link could lead to the player's own files, or back into the folder forever.
    private static IEnumerable<FileInfo> EnumerateFiles(DirectoryInfo folder)
    {
        ThrowIfLink(folder);
        foreach (FileSystemInfo item in folder.EnumerateFileSystemInfos())
        {
            if (item is DirectoryInfo subfolder)
            {
                foreach (FileInfo file in EnumerateFiles(subfolder))
                    yield return file;
            }
            else
            {
                ThrowIfLink(item);
                yield return (FileInfo)item;
            }
        }
    }

    private static void ThrowIfLink(FileSystemInfo item)
    {
        if (item.LinkTarget is not null)
            throw new InvalidDataException($"\"{item.FullName}\" is a link, which a disc can't have.");
    }

    private static DiscFile CreateFile(string path, FileInfo file)
    {
        // Some tools include the padding that follows the executable on the disc.
        long size = path.Equals("sys/main.dol", StringComparison.OrdinalIgnoreCase) ? ReadDolSize(file) : file.Length;
        return new(path, size, () => new RangeStream(
            File.OpenHandle(file.FullName, options: FileOptions.Asynchronous | FileOptions.SequentialScan), 0, size, ownsFile: true));
    }

    private static long ReadDolSize(FileInfo file)
    {
        byte[] header = new byte[GameCubeHeader.DolHeaderSize];
        using FileStream stream = file.OpenRead();
        long size = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length ? GameCubeHeader.GetDolSize(header) : long.MaxValue;
        return size <= file.Length ? size : throw new InvalidDataException($"\"{file.FullName}\" is incomplete.");
    }
}
