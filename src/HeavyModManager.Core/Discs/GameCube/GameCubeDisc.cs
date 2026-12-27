using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Games;
using Microsoft.Win32.SafeHandles;

namespace HeavyModManager.Core.Discs.GameCube;

/// <summary>
/// An uncompressed image of a GameCube disc (ISO or GCM).
/// </summary>
/// <remarks>
/// Files are laid out as Dolphin extracts them: system files in <c>sys/</c>, and the game's own in <c>files/</c>.
/// </remarks>
public sealed class GameCubeDisc : IDisc
{
    private readonly SafeFileHandle image;
    private readonly long imageSize;

    private GameCubeDisc(SafeFileHandle image)
    {
        this.image = image;
        imageSize = RandomAccess.GetLength(image);

        byte[] boot = Read(0, GameCubeHeader.BootSize);
        Id = GameCubeHeader.ReadId(boot);

        uint dolOffset = GameCubeHeader.ReadUInt32(boot, GameCubeHeader.BootDolOffset);
        uint fileTableOffset = GameCubeHeader.ReadUInt32(boot, GameCubeHeader.BootFileTableOffset);
        uint fileTableSize = GameCubeHeader.ReadUInt32(boot, GameCubeHeader.BootFileTableSize);
        if (fileTableSize > GameCubeHeader.MaxFileTableSize)
            throw new InvalidDataException($"The disc's file table claims to have {fileTableSize} bytes.");

        byte[] apploader = Read(GameCubeHeader.ApploaderOffset, GameCubeHeader.ApploaderHeaderSize);
        long apploaderSize = (long)GameCubeHeader.ApploaderHeaderSize + GameCubeHeader.ReadUInt32(apploader, 0x14) + GameCubeHeader.ReadUInt32(apploader, 0x18);

        Files =
        [
            CreateFile("sys/boot.bin", 0, GameCubeHeader.BootSize),
            CreateFile("sys/bi2.bin", GameCubeHeader.BootSize, GameCubeHeader.ApploaderOffset - GameCubeHeader.BootSize),
            CreateFile("sys/apploader.img", GameCubeHeader.ApploaderOffset, apploaderSize),
            CreateFile("sys/main.dol", dolOffset, GameCubeHeader.GetDolSize(Read(dolOffset, GameCubeHeader.DolHeaderSize))),
            CreateFile("sys/fst.bin", fileTableOffset, fileTableSize),
            .. GameCubeFileTable.Parse(Read(fileTableOffset, (int)fileTableSize)).Select(entry => CreateFile(entry.Path, entry.Offset, entry.Size)),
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
