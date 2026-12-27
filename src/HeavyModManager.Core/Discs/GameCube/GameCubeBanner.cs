using HeavyModManager.Core.Games;
using System.Text;

namespace HeavyModManager.Core.Discs.GameCube;

/// <summary>
/// Reads the banner that the GameCube's menu and Dolphin show for a disc.
/// </summary>
internal static class GameCubeBanner
{
    /// <summary>The banner's path on the disc.</summary>
    public const string Path = "files/opening.bnr";

    /// <summary>How much of the banner <see cref="ReadTitle"/> needs. European banners go on with more languages.</summary>
    public const int Size = 0x1960;

    private const int TitleOffset = 0x1860;
    private const int TitleSize = 0x40;

    private static readonly Encoding western = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private static readonly Encoding japanese = CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    /// <summary>
    /// Reads the game's full title, in the banner's first language.
    /// </summary>
    /// <param name="banner">The first <see cref="Size"/> bytes of the banner.</param>
    /// <param name="region">The disc's region, which decides how text is stored.</param>
    /// <returns>The title, or <see langword="null"/> if the banner is damaged or has none.</returns>
    public static string? ReadTitle(ReadOnlySpan<byte> banner, Region region)
    {
        if (banner.Length < Size || !(banner.StartsWith("BNR1"u8) || banner.StartsWith("BNR2"u8)))
            return null;

        ReadOnlySpan<byte> title = banner.Slice(TitleOffset, TitleSize);
        int end = title.IndexOf((byte)0);
        string text = (region is Region.Japan ? japanese : western).GetString(end < 0 ? title : title[..end]);
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length is 0 || text.Any(char.IsControl) ? null : text;
    }
}
