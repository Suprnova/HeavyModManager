using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Games;

namespace HeavyModManager.Core.Discs.GameCube;

/// <summary>
/// A folder that a GameCube disc was extracted into, with its system files in <c>sys/</c> and the game's own in <c>files/</c>.
/// </summary>
public sealed class GameCubeFolder : IDisc
{
    private static readonly string[] discFolders = ["sys", "files"];

    private GameCubeFolder(string folder, byte[] boot)
    {
        if (!Directory.Exists(Path.Combine(folder, "files")))
            throw new InvalidDataException($"\"{folder}\" has no \"files\" folder.");

        Id = GameCubeHeader.ReadId(boot);
        Files =
        [
            .. discFolders
                .SelectMany(name => EnumerateFiles(new(Path.Combine(folder, name))))
                .Select(file => CreateFile(Path.GetRelativePath(folder, file.FullName).Replace(Path.DirectorySeparatorChar, '/'), file)),
        ];

        if (GameCubeHeader.SystemFiles.Except(Files.Where(file => file.Size > 0).Select(file => file.Path), StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } missing)
            throw new InvalidDataException($"\"{folder}\" has no \"{missing}\", or it's empty.");
    }

    /// <inheritdoc/>
    public DiscId Id { get; }

    /// <inheritdoc/>
    public IReadOnlyList<DiscFile> Files { get; }

    /// <summary>
    /// Opens a folder and lists its files.
    /// </summary>
    /// <param name="path">The path of the folder that holds <c>sys/</c> and <c>files/</c>.</param>
    /// <returns>The disc, or <see langword="null"/> if the folder isn't an extracted GameCube disc.</returns>
    /// <exception cref="InvalidDataException">The disc is damaged or incomplete, or contains a link.</exception>
    /// <exception cref="IOException">A file can't be read.</exception>
    public static GameCubeFolder? TryOpen(string path)
    {
        DirectoryInfo sys = new(Path.Combine(path, "sys"));
        ThrowIfLink(sys);
        FileInfo file = new(Path.Combine(sys.FullName, "boot.bin"));
        ThrowIfLink(file);
        if (!file.Exists)
        {
            Log.Warn($"\"{path}\" isn't an extracted GameCube disc: it has no \"sys/boot.bin\".");
            return null;
        }

        if (file.Length is not GameCubeHeader.BootSize)
            throw new InvalidDataException($"\"{file.FullName}\" has {file.Length} bytes instead of {GameCubeHeader.BootSize}.");

        byte[] boot = File.ReadAllBytes(file.FullName);
        if (GameCubeHeader.IsDisc(boot))
            return new(path, boot);

        Log.Warn($"\"{file.FullName}\" isn't from a GameCube disc: {GameCubeHeader.DescribeStart(boot)}");
        return null;
    }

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

        // A pipe on Linux or macOS looks like an empty file, but opening it can wait forever.
        return new(path, size, () => size is 0 ? Stream.Null : new RangeStream(
            File.OpenHandle(file.FullName, options: FileOptions.Asynchronous | FileOptions.SequentialScan), 0, size, ownsFile: true));
    }

    private static long ReadDolSize(FileInfo file)
    {
        long size = GameCubeHeader.DolHeaderSize;
        if (file.Length >= size)
        {
            byte[] header = new byte[GameCubeHeader.DolHeaderSize];
            using FileStream stream = file.OpenRead();
            stream.ReadExactly(header);
            size = GameCubeHeader.GetDolSize(header);
        }

        return size <= file.Length ? size : throw new InvalidDataException($"\"{file.FullName}\" has {file.Length} bytes, but its header needs {size}.");
    }
}
