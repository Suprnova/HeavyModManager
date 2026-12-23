using HeavyModManager.Core.Games;

namespace HeavyModManager.Core.Discs;

/// <summary>
/// A folder that a GameCube disc was extracted into, with its system files in <c>sys/</c> and the game's own in <c>files/</c>.
/// </summary>
public sealed class FolderDisc : IDisc
{
    private const FileOptions ReadOptions = FileOptions.Asynchronous | FileOptions.SequentialScan;
    private const string DolPath = "sys/main.dol";

    private static readonly string[] discFolders = ["sys", "files"];

    private FolderDisc(string folder)
    {
        string boot = Path.Combine(folder, "sys", "boot.bin");
        Id = GameCubeHeader.ReadId(File.Exists(boot) ? File.ReadAllBytes(boot) : []);
        Files =
        [
            .. discFolders
                .SelectMany(name => new DirectoryInfo(Path.Combine(folder, name)).EnumerateFiles("*", SearchOption.AllDirectories))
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
    /// <exception cref="InvalidDataException">The folder isn't a GameCube disc, or its executable is incomplete.</exception>
    /// <exception cref="IOException">A file can't be read, or <c>files/</c> is missing.</exception>
    public static FolderDisc Open(string path) => new(path);

    /// <summary>
    /// Does nothing, because a folder isn't kept open.
    /// </summary>
    public void Dispose()
    {
    }

    private static DiscFile CreateFile(string path, FileInfo file)
    {
        if (!path.Equals(DolPath, StringComparison.OrdinalIgnoreCase))
            return new(path, file.Length, () => Open(file));

        // Some tools include the padding that follows the executable on the disc.
        long size = ReadDolSize(file);
        return new(path, size, () => new RangeStream(File.OpenHandle(file.FullName, options: ReadOptions), 0, size, ownsFile: true));
    }

    private static long ReadDolSize(FileInfo file)
    {
        byte[] header = new byte[GameCubeHeader.DolHeaderSize];
        using FileStream stream = file.OpenRead();
        long size = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length ? GameCubeHeader.GetDolSize(header) : long.MaxValue;
        return size <= file.Length ? size : throw new InvalidDataException($"\"{file.FullName}\" is incomplete.");
    }

    private static FileStream Open(FileInfo file) =>
        new(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, ReadOptions);
}
