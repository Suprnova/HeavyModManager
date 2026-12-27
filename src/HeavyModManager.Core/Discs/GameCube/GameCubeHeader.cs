using HeavyModManager.Core.Games;
using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace HeavyModManager.Core.Discs.GameCube;

/// <summary>
/// Reads the parts of a GameCube disc that its images and extracted folders share.
/// </summary>
internal static class GameCubeHeader
{
    /// <summary>The size of <c>boot.bin</c>, the disc's header.</summary>
    public const int BootSize = 0x440;

    /// <summary>The offset of <c>apploader.img</c> on a disc.</summary>
    public const int ApploaderOffset = 0x2440;

    /// <summary>The size of the header of <c>apploader.img</c>.</summary>
    public const int ApploaderHeaderSize = 0x20;

    /// <summary>The offset of the last 32 bytes of the title in <c>boot.bin</c>, which are always zeros on a disc.</summary>
    public const int BootTitleEndOffset = 0x3E0;

    /// <summary>The offset of the <c>main.dol</c> offset field in <c>boot.bin</c>.</summary>
    public const int BootDolOffset = 0x420;

    /// <summary>The offset of the <c>fst.bin</c> offset field in <c>boot.bin</c>.</summary>
    public const int BootFileTableOffset = 0x424;

    /// <summary>The offset of the <c>fst.bin</c> size field in <c>boot.bin</c>.</summary>
    public const int BootFileTableSize = 0x428;

    /// <summary>The largest <c>fst.bin</c> that's accepted. Real ones take a few tens of kilobytes.</summary>
    public const uint MaxFileTableSize = 1024 * 1024;

    /// <summary>The size of the header of <c>main.dol</c>, the game's executable.</summary>
    public const int DolHeaderSize = 0x100;

    /// <summary>How much of a disc <see cref="IsDisc"/> needs.</summary>
    public const int MagicEnd = 0x20;

    /// <summary>The five system files of a GameCube disc.</summary>
    public static readonly string[] SystemFiles = ["sys/boot.bin", "sys/bi2.bin", "sys/apploader.img", "sys/main.dol", "sys/fst.bin"];

    private const uint Magic = 0xC2339F3D;

    // The SDK's sample ID, which other prototypes can share. Its letters don't give a game or a region.
    private const string RatProtoId = "RELSAB";

    private const int DolSectionCount = 18;

    private static readonly SearchValues<byte> idCharacters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"u8);

    /// <summary>
    /// Checks whether data is the start of a GameCube disc.
    /// </summary>
    /// <param name="start">The first <see cref="MagicEnd"/> bytes, or more.</param>
    public static bool IsDisc(ReadOnlySpan<byte> start) => start.Length >= MagicEnd && ReadUInt32(start, 0x1C) is Magic;

    /// <summary>
    /// Explains for the log why <see cref="IsDisc"/> refused data. The first bytes usually tell what kind of file it is.
    /// </summary>
    public static string DescribeStart(ReadOnlySpan<byte> start) => start.Length < MagicEnd
        ? $"it has only {start.Length} bytes."
        : $"it starts with {Convert.ToHexString(start[..8])}, and has {ReadUInt32(start, 0x1C):X8} at 0x1C instead of {Magic:X8}.";

    /// <summary>
    /// Identifies a disc.
    /// </summary>
    /// <param name="boot">The contents of <c>boot.bin</c>.</param>
    /// <exception cref="InvalidDataException">The header is damaged.</exception>
    public static DiscId ReadId(ReadOnlySpan<byte> boot)
    {
        if (boot.Length != BootSize || boot[..6].ContainsAnyExcept(idCharacters))
            throw new InvalidDataException($"The disc's header has {boot.Length} bytes, and its game ID is {Convert.ToHexString(boot[..Math.Min(boot.Length, 6)])}.");

        string rawId = Encoding.ASCII.GetString(boot[..6]);
        return new(GetGame(rawId, discNumber: boot[6]), Platform.GameCube, GetRegion(rawId), Revision: boot[7], rawId);
    }

    /// <summary>
    /// Works out the size of <c>main.dol</c> from its sections, because a disc doesn't record it.
    /// </summary>
    /// <param name="dolHeader">The first <see cref="DolHeaderSize"/> bytes of <c>main.dol</c>.</param>
    public static long GetDolSize(ReadOnlySpan<byte> dolHeader)
    {
        long size = DolHeaderSize;
        for (int section = 0; section < DolSectionCount; section++)
            size = Math.Max(size, (long)ReadUInt32(dolHeader, section * 4) + ReadUInt32(dolHeader, 0x90 + (section * 4)));

        return size;
    }

    public static uint ReadUInt32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);

    // GU3 and GU4 are THQ's "2 Games in 1" sets, whose discs share an ID.
    private static Game GetGame(string rawId, int discNumber) => (rawId[..3], discNumber) switch
    {
        ("GIH", _) => Game.Scooby,
        ("GQP", _) => Game.Bfbb,
        ("GGV", _) => Game.Movie,
        ("GIC", _) => Game.Incredibles,
        ("GIQ", _) => Game.Underminer,
        ("GU3" or "GU4", 0) => Game.Movie,
        ("GU4", 1) => Game.Bfbb,
        _ when rawId is RatProtoId => Game.RatProto,
        _ => Game.Unknown,
    };

    private static Region GetRegion(string rawId) => rawId[3] switch
    {
        _ when rawId is RatProtoId => Region.Usa,
        'E' => Region.Usa,
        'P' or 'X' or 'Y' => Region.Europe,
        'F' => Region.France,
        'D' => Region.Germany,
        'I' => Region.Italy,
        'J' => Region.Japan,
        'H' => Region.Netherlands,
        'S' => Region.Spain,
        _ => Region.Unknown,
    };
}
