using System.Buffers.Binary;
using System.Text;

namespace HeavyModManager.Core.Tests.Discs.GameCube;

/// <summary>
/// Builds a tiny GameCube disc image. Its fields can be changed before <see cref="ToArray"/> to damage it.
/// </summary>
internal sealed class GameCubeImage
{
    public const int FileTableOffset = 0x3000;
    public const int DolOffset = 0x2800;
    public const int DolSize = 0x140;

    private const int FilesOffset = 0x5000;

    private readonly byte[] data;

    /// <param name="table">
    /// The disc's files and folders in order, without the root. A folder has no contents, and an end instead: the index of the entry after its last one.
    /// </param>
    public GameCubeImage(params (string Name, byte[]? Contents, int End)[] table)
        : this(zeroDolPadding: false, table)
    {
    }

    public GameCubeImage(bool zeroDolPadding, params (string Name, byte[]? Contents, int End)[] table)
    {
        data = new byte[FilesOffset + table.Sum(entry => entry.Contents?.Length ?? 0)];
        "GQPE78"u8.CopyTo(data);
        Write(0x1C, 0xC2339F3D);
        Write(0x420, DolOffset);
        Write(0x424, FileTableOffset);

        // The apploader's code and trailer sizes.
        Write(0x2454, 0x30);
        Write(0x2458, 0x10);

        // The executable has one text and one data section. The bytes after them are padding.
        Write(DolOffset, 0x100);
        Write(DolOffset + 0x90, 0x20);
        Write(DolOffset + 0x1C, 0x120);
        Write(DolOffset + 0xAC, 0x20);
        data.AsSpan(DolOffset + 0x100, DolSize - 0x100).Fill(0xAA);
        if (!zeroDolPadding)
            data.AsSpan(DolOffset + DolSize, 0x20).Fill(0xFF);

        int namesOffset = FileTableOffset + ((table.Length + 1) * 12);
        int nameOffset = 0;
        int fileOffset = FilesOffset;
        Write(FileTableOffset, 0x01000000);
        Write(FileTableOffset + 8, (uint)table.Length + 1);
        for (int i = 0; i < table.Length; i++)
        {
            (string name, byte[]? contents, int end) = table[i];
            int entry = FileTableOffset + ((i + 1) * 12);
            Write(entry, (contents is null ? 0x01000000u : 0) | (uint)nameOffset);
            Write(entry + 4, contents is null ? 0 : (uint)fileOffset);
            Write(entry + 8, (uint)(contents?.Length ?? end));
            contents?.CopyTo(data, fileOffset);
            fileOffset += contents?.Length ?? 0;
            nameOffset += Encoding.Latin1.GetBytes(name, data.AsSpan(namesOffset + nameOffset)) + 1;
        }

        Write(0x428, (uint)(namesOffset + nameOffset - FileTableOffset));
    }

    public GameCubeImage Write(int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
        return this;
    }

    public GameCubeImage WriteId(string id, byte discNumber = 0, byte revision = 0)
    {
        Encoding.Latin1.GetBytes(id, data);
        data[6] = discNumber;
        data[7] = revision;
        return this;
    }

    public byte[] ToArray() => data;
}
