using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Storage;
using Microsoft.Win32.SafeHandles;
using System.Buffers;

namespace HeavyModManager.Core.Discs.GameCube;

/// <summary>
/// Writes a GameCube disc image with the original disc layout from a <see cref="Manifest"/> and an <see cref="ObjectStore"/>.
/// </summary>
internal static class GameCubeImageWriter
{
    /// <summary>The length of a standard GameCube disc image in bytes.</summary>
    public const long StandardImageSize = 1_459_978_240;

    private const int BufferSize = 1024 * 1024;

    /// <summary>
    /// Computes the byte length the image will have for a manifest, after validating its layout.
    /// </summary>
    /// <exception cref="InvalidDataException">The manifest doesn't match a valid original-layout GameCube image.</exception>
    public static long GetImageLength(Manifest manifest, ObjectStore store, long minimumSize = StandardImageSize) =>
        Prepare(manifest, store, minimumSize).ImageLength;

    /// <summary>
    /// Writes the image to <paramref name="path"/>, validating everything before creating the file.
    /// </summary>
    /// <param name="manifest">The files of the game.</param>
    /// <param name="store">The store holding the files' contents.</param>
    /// <param name="path">Where to write the image.</param>
    /// <param name="progress">Told about progress at most once per percent.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidDataException">The manifest doesn't match a valid original-layout GameCube image.</exception>
    public static Task WriteAsync(Manifest manifest, ObjectStore store, string path, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default) =>
        WriteAsync(manifest, store, path, StandardImageSize, progress, cancellationToken);

    internal static async Task WriteAsync(Manifest manifest, ObjectStore store, string path, long minimumSize, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(path);

        (IReadOnlyList<Placement> placements, long imageLength) = Prepare(manifest, store, minimumSize);
        long total = placements.Sum(placement => placement.Size);
        ProgressReporter reporter = new(progress, total);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            using SafeFileHandle output = File.OpenHandle(path, FileMode.Create, FileAccess.Write, FileShare.None, FileOptions.Asynchronous);
            RandomAccess.SetLength(output, imageLength);

            foreach (Placement placement in placements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await CopyObjectAsync(store, placement, output, buffer, reporter, cancellationToken).ConfigureAwait(false);
            }

            RandomAccess.FlushToDisk(output);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static (IReadOnlyList<Placement> Placements, long ImageLength) Prepare(Manifest manifest, ObjectStore store, long minimumSize)
    {
        ValidateSystemFiles(manifest);

        ManifestEntry bootEntry = manifest.Entries["sys/boot.bin"];
        if (bootEntry.Size != GameCubeHeader.BootSize)
            throw new InvalidDataException($"\"sys/boot.bin\" has {bootEntry.Size} bytes instead of {GameCubeHeader.BootSize}.");

        ManifestEntry bi2Entry = manifest.Entries["sys/bi2.bin"];
        long bi2Size = GameCubeHeader.ApploaderOffset - GameCubeHeader.BootSize;
        if (bi2Entry.Size != bi2Size)
            throw new InvalidDataException($"\"sys/bi2.bin\" has {bi2Entry.Size} bytes instead of {bi2Size}.");

        byte[] boot = ReadObject(store, bootEntry);
        uint dolOffset = GameCubeHeader.ReadUInt32(boot, GameCubeHeader.BootDolOffset);
        uint fileTableOffset = GameCubeHeader.ReadUInt32(boot, GameCubeHeader.BootFileTableOffset);
        uint fileTableSize = GameCubeHeader.ReadUInt32(boot, GameCubeHeader.BootFileTableSize);
        if (fileTableSize > GameCubeHeader.MaxFileTableSize)
            throw new InvalidDataException($"The disc's file table claims to have {fileTableSize} bytes.");

        ManifestEntry fstEntry = manifest.Entries["sys/fst.bin"];
        if (fstEntry.Size != fileTableSize)
            throw new InvalidDataException($"\"sys/fst.bin\" has {fstEntry.Size} bytes, but the header says {fileTableSize}.");

        byte[] fst = ReadObject(store, fstEntry);
        IReadOnlyList<GameCubeFileEntry> table = GameCubeFileTable.Parse(fst);
        ValidateFileTableEntries(manifest, table);

        List<Placement> all =
        [
            new(0, bootEntry.Size, bootEntry.Hash),
            new(GameCubeHeader.BootSize, bi2Entry.Size, bi2Entry.Hash),
            new(GameCubeHeader.ApploaderOffset, manifest.Entries["sys/apploader.img"].Size, manifest.Entries["sys/apploader.img"].Hash),
            new(dolOffset, manifest.Entries["sys/main.dol"].Size, manifest.Entries["sys/main.dol"].Hash),
            new(fileTableOffset, fstEntry.Size, fstEntry.Hash),
            .. table.Select(entry =>
            {
                ManifestEntry manifestEntry = manifest.Entries[entry.Path];
                return new Placement(entry.Offset, manifestEntry.Size, manifestEntry.Hash);
            }),
        ];

        List<Placement> unique = ValidateAndDeduplicate(all);
        long maxEnd = all.Count == 0 ? 0 : all.Max(placement => placement.Offset + placement.Size);
        return (unique, Math.Max(minimumSize, maxEnd));
    }

    private static void ValidateSystemFiles(Manifest manifest)
    {
        HashSet<string> allowed = [with(StringComparer.OrdinalIgnoreCase), .. GameCubeHeader.SystemFiles];
        foreach (string path in manifest.Entries.Keys.Where(path => path.StartsWith("sys/", StringComparison.OrdinalIgnoreCase)))
        {
            if (!allowed.Contains(path))
                throw new InvalidDataException($"Unexpected file in \"sys/\": \"{path}\".");
        }

        if (GameCubeHeader.SystemFiles.FirstOrDefault(path => !manifest.Entries.ContainsKey(path)) is { } missing)
            throw new InvalidDataException($"The manifest is missing \"{missing}\".");
    }

    private static void ValidateFileTableEntries(Manifest manifest, IReadOnlyList<GameCubeFileEntry> table)
    {
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (GameCubeFileEntry entry in table)
        {
            if (!seen.Add(entry.Path))
                throw new InvalidDataException($"The disc's file table lists \"{entry.Path}\" more than once, ignoring case.");

            if (!manifest.Entries.TryGetValue(entry.Path, out ManifestEntry manifestEntry))
                throw new InvalidDataException($"The disc's file table lists \"{entry.Path}\", which isn't in the manifest.");

            if (manifestEntry.Size != entry.Size)
                throw new InvalidDataException($"\"{entry.Path}\" has {manifestEntry.Size} bytes in the manifest, but the file table says {entry.Size}.");
        }

        int manifestFileCount = manifest.Entries.Keys.Count(path => path.StartsWith("files/", StringComparison.OrdinalIgnoreCase));
        if (table.Count != manifestFileCount)
            throw new InvalidDataException($"The disc's file table lists {table.Count} files, but the manifest has {manifestFileCount} files under \"files/\".");
    }

    private static List<Placement> ValidateAndDeduplicate(List<Placement> all)
    {
        List<Placement> unique = [];
        Placement? active = null;
        foreach (Placement current in all.Where(placement => placement.Size > 0).OrderBy(placement => placement.Offset).ThenBy(placement => placement.End))
        {
            if (active is { } previous && current.Offset < previous.End)
            {
                if (current != previous)
                    throw new InvalidDataException($"Files overlap partially or have different contents at offset 0x{current.Offset:X}.");

                continue;
            }

            unique.Add(current);
            active = current;
        }

        return unique;
    }

    private static byte[] ReadObject(ObjectStore store, ManifestEntry entry)
    {
        byte[] data = new byte[entry.Size];
        using FileStream stream = store.OpenRead(entry.Hash);
        stream.ReadExactly(data);
        return data;
    }

    private static async Task CopyObjectAsync(ObjectStore store, Placement placement, SafeFileHandle output, byte[] buffer, ProgressReporter reporter, CancellationToken cancellationToken)
    {
        using FileStream input = store.OpenRead(placement.Hash);
        long written = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await RandomAccess.WriteAsync(output, buffer.AsMemory(0, read), placement.Offset + written, cancellationToken).ConfigureAwait(false);
            written += read;
            reporter.Add(read);
        }

        if (written != placement.Size)
            throw new InvalidDataException($"Stored object {placement.Hash} has {written} bytes instead of {placement.Size}.");
    }

    private readonly record struct Placement(long Offset, long Size, ContentHash Hash)
    {
        public long End => Offset + Size;
    }
}
