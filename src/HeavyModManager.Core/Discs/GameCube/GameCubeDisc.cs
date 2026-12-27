using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using Microsoft.Win32.SafeHandles;
using System.Text;

namespace HeavyModManager.Core.Discs.GameCube;

/// <summary>
/// An uncompressed image of a GameCube disc (ISO or GCM).
/// </summary>
/// <remarks>
/// Files are laid out as Dolphin extracts them: system files in <c>sys/</c>, and the game's own in <c>files/</c>.
/// </remarks>
public sealed class GameCubeDisc : IDisc
{
    private const int ApploaderOffset = 0x2440;
    private const int ApploaderHeaderSize = 0x20;
    private const int FileTableEntrySize = 12;

    // Real tables take a few tens of kilobytes.
    private const uint MaxFileTableSize = 1024 * 1024;

    private readonly SafeFileHandle image;
    private readonly long imageSize;

    private GameCubeDisc(SafeFileHandle image)
    {
        this.image = image;
        imageSize = RandomAccess.GetLength(image);

        byte[] boot = Read(0, GameCubeHeader.BootSize);
        Id = GameCubeHeader.ReadId(boot);

        uint dolOffset = GameCubeHeader.ReadUInt32(boot, 0x420);
        uint fileTableOffset = GameCubeHeader.ReadUInt32(boot, 0x424);
        uint fileTableSize = GameCubeHeader.ReadUInt32(boot, 0x428);
        if (fileTableSize > MaxFileTableSize)
            throw new InvalidDataException($"The disc's file table claims to have {fileTableSize} bytes.");

        byte[] apploader = Read(ApploaderOffset, ApploaderHeaderSize);
        long apploaderSize = (long)ApploaderHeaderSize + GameCubeHeader.ReadUInt32(apploader, 0x14) + GameCubeHeader.ReadUInt32(apploader, 0x18);

        Files =
        [
            CreateFile("sys/boot.bin", 0, GameCubeHeader.BootSize),
            CreateFile("sys/bi2.bin", GameCubeHeader.BootSize, ApploaderOffset - GameCubeHeader.BootSize),
            CreateFile("sys/apploader.img", ApploaderOffset, apploaderSize),
            CreateFile("sys/main.dol", dolOffset, GameCubeHeader.GetDolSize(Read(dolOffset, GameCubeHeader.DolHeaderSize))),
            CreateFile("sys/fst.bin", fileTableOffset, fileTableSize),
            .. ReadFileTable(Read(fileTableOffset, (int)fileTableSize)),
        ];

        // Files that overlap could claim far more contents than the image has.
        long total = Files.Sum(file => file.Size);
        if (total > imageSize)
            throw new InvalidDataException($"The disc's files claim to have {total} bytes, but the image has {imageSize}.");
    }

    /// <inheritdoc/>
    public DiscId Id { get; }

    /// <inheritdoc/>
    public IReadOnlyList<DiscFile> Files { get; }

    /// <summary>
    /// Opens an image and reads its list of files.
    /// </summary>
    /// <param name="path">The path of the image.</param>
    /// <returns>The disc, which keeps the image open until it's disposed, or <see langword="null"/> if the file isn't a GameCube disc image.</returns>
    /// <exception cref="InvalidDataException">The image is damaged or incomplete.</exception>
    /// <exception cref="IOException">The image can't be read.</exception>
    public static GameCubeDisc? TryOpen(string path)
    {
        SafeFileHandle image = File.OpenHandle(path, options: FileOptions.Asynchronous);
        try
        {
            byte[] start = new byte[GameCubeHeader.MagicEnd];
            int read = RandomAccess.Read(image, start, 0);
            if (GameCubeHeader.IsDisc(start.AsSpan(0, read)))
                return new(image);

            Log.Warn($"\"{path}\" isn't a GameCube disc image: {GameCubeHeader.DescribeStart(start.AsSpan(0, read))}");
            image.Dispose();
            return null;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Closes the image.
    /// </summary>
    public void Dispose() => image.Dispose();

    // The table lists a folder's contents right after it, and the folder records where they end.
    private IEnumerable<DiscFile> ReadFileTable(byte[] table)
    {
        if (table.Length < FileTableEntrySize)
            throw new InvalidDataException($"The disc's file table has only {table.Length} bytes.");

        uint count = GameCubeHeader.ReadUInt32(table, 8);
        if (count * (long)FileTableEntrySize > table.Length)
            throw new InvalidDataException($"The disc's file table claims to have {count} entries, but only has {table.Length} bytes.");

        int namesOffset = (int)count * FileTableEntrySize;
        Stack<(string Path, uint End)> folders = new([("files", count)]);
        for (int i = 1; i < count; i++)
        {
            while (i == folders.Peek().End)
                folders.Pop();

            int entry = i * FileTableEntrySize;
            uint typeAndName = GameCubeHeader.ReadUInt32(table, entry);
            uint offset = GameCubeHeader.ReadUInt32(table, entry + 4);
            uint sizeOrEnd = GameCubeHeader.ReadUInt32(table, entry + 8);
            string path = $"{folders.Peek().Path}/{ReadName(table.AsSpan(namesOffset), typeAndName & 0xFFFFFF)}";

            switch (typeAndName >> 24)
            {
                case 0:
                    yield return CreateFile(path, offset, sizeOrEnd);
                    break;
                case 1 when sizeOrEnd > i && sizeOrEnd <= folders.Peek().End:
                    PortablePath.ThrowIfInvalid(path);
                    folders.Push((path, sizeOrEnd));
                    break;
                default:
                    throw new InvalidDataException($"Entry {i} of the disc's file table, \"{path}\", isn't a file or a folder that fits in its parent.");
            }
        }
    }

    private static string ReadName(ReadOnlySpan<byte> names, uint offset)
    {
        if (offset >= names.Length)
            throw new InvalidDataException($"A name in the disc's file table starts at 0x{offset:X}, after the table's end.");

        ReadOnlySpan<byte> name = names[(int)offset..];
        int length = name.IndexOf((byte)0);
        return length >= 0 ? Encoding.Latin1.GetString(name[..length]) : throw new InvalidDataException($"The name at 0x{offset:X} in the disc's file table has no end.");
    }

    private DiscFile CreateFile(string path, long offset, long size)
    {
        CheckRange(offset, size);
        return new(path, size, () => new RangeStream(image, offset, size));
    }

    private byte[] Read(long offset, int size)
    {
        CheckRange(offset, size);
        byte[] data = new byte[size];
        using RangeStream stream = new(image, offset, size);
        stream.ReadExactly(data);
        return data;
    }

    private void CheckRange(long offset, long size)
    {
        if (offset + size > imageSize)
            throw new InvalidDataException($"The disc has {size} bytes at 0x{offset:X}, but the image ends at 0x{imageSize:X}.");
    }
}
