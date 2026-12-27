using HeavyModManager.Core.Storage;
using System.Text;

namespace HeavyModManager.Core.Discs.GameCube;

/// <summary>
/// A file entry read from a GameCube disc's file table (<c>sys/fst.bin</c>).
/// </summary>
/// <param name="Path">The path under <c>files/</c>, which is a valid <see cref="PortablePath"/>.</param>
/// <param name="Offset">The offset of the file's contents in the disc image.</param>
/// <param name="Size">The size of the file in bytes.</param>
internal sealed record GameCubeFileEntry(string Path, long Offset, long Size);

/// <summary>
/// Reads a GameCube disc's file table (<c>sys/fst.bin</c>).
/// </summary>
internal static class GameCubeFileTable
{
    private const int EntrySize = 12;

    /// <summary>
    /// Parses the file entries from a GameCube file table.
    /// </summary>
    /// <param name="table">The raw bytes of <c>sys/fst.bin</c>.</param>
    /// <returns>The files listed in the table, in order.</returns>
    /// <exception cref="InvalidDataException">The table is damaged or contains an invalid path.</exception>
    public static IReadOnlyList<GameCubeFileEntry> Parse(ReadOnlySpan<byte> table)
    {
        if (table.Length < EntrySize)
            throw new InvalidDataException($"The disc's file table has only {table.Length} bytes.");

        uint count = GameCubeHeader.ReadUInt32(table, 8);
        if (count * (long)EntrySize > table.Length)
            throw new InvalidDataException($"The disc's file table claims to have {count} entries, but only has {table.Length} bytes.");

        int namesOffset = (int)count * EntrySize;
        ReadOnlySpan<byte> names = table[namesOffset..];
        List<GameCubeFileEntry> files = [];

        // The table lists a folder's contents right after it, and the folder records where they end.
        Stack<(string Path, uint End)> folders = new([("files", count)]);
        for (int i = 1; i < count; i++)
        {
            while (i == folders.Peek().End)
                folders.Pop();

            int entry = i * EntrySize;
            uint typeAndName = GameCubeHeader.ReadUInt32(table, entry);
            uint offset = GameCubeHeader.ReadUInt32(table, entry + 4);
            uint sizeOrEnd = GameCubeHeader.ReadUInt32(table, entry + 8);
            string path = $"{folders.Peek().Path}/{ReadName(names, typeAndName & 0xFFFFFF)}";

            switch (typeAndName >> 24)
            {
                case 0:
                    PortablePath.ThrowIfInvalid(path);
                    files.Add(new(path, offset, sizeOrEnd));
                    break;
                case 1 when sizeOrEnd > i && sizeOrEnd <= folders.Peek().End:
                    PortablePath.ThrowIfInvalid(path);
                    folders.Push((path, sizeOrEnd));
                    break;
                default:
                    throw new InvalidDataException($"Entry {i} of the disc's file table, \"{path}\", isn't a file or a folder that fits in its parent.");
            }
        }

        return files;
    }

    private static string ReadName(ReadOnlySpan<byte> names, uint offset)
    {
        if (offset >= names.Length)
            throw new InvalidDataException($"A name in the disc's file table starts at 0x{offset:X}, after the table's end.");

        ReadOnlySpan<byte> name = names[(int)offset..];
        int length = name.IndexOf((byte)0);
        return length >= 0 ? Encoding.Latin1.GetString(name[..length]) : throw new InvalidDataException($"The name at 0x{offset:X} in the disc's file table has no end.");
    }
}
