using HeavyModManager.App.Lang;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using System.Globalization;

namespace HeavyModManager.App;

/// <summary>
/// The localized text the UI shows for models.
/// </summary>
internal static class DisplayNames
{
    public static string GetName(Game game) => game switch
    {
        Game.Scooby => Strings.GameScooby,
        Game.Bfbb => Strings.GameBfbb,
        Game.Movie => Strings.GameMovie,
        Game.Incredibles => Strings.GameIncredibles,
        Game.Underminer => Strings.GameUnderminer,
        Game.RatProto => Strings.GameRatProto,
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    public static string GetName(Platform platform) => platform switch
    {
        Platform.GameCube => Strings.PlatformGameCube,
        Platform.PlayStation2 => Strings.PlatformPlayStation2,
        Platform.Xbox => Strings.PlatformXbox,
        _ => throw new ArgumentOutOfRangeException(nameof(platform)),
    };

    public static string GetName(Region region) => region switch
    {
        Region.Unknown => Strings.RegionUnknown,
        Region.Usa => Strings.RegionUsa,
        Region.Europe => Strings.RegionEurope,
        Region.France => Strings.RegionFrance,
        Region.Germany => Strings.RegionGermany,
        Region.Italy => Strings.RegionItaly,
        Region.Japan => Strings.RegionJapan,
        Region.Netherlands => Strings.RegionNetherlands,
        Region.Spain => Strings.RegionSpain,
        _ => throw new ArgumentOutOfRangeException(nameof(region)),
    };

    /// <summary>
    /// Names a base that the player hasn't named.
    /// </summary>
    /// <param name="title">The title the game gives itself, if it has one.</param>
    /// <param name="disc">What the game's disc is.</param>
    public static string GetDefaultName(string? title, DiscId disc) =>
        Format(
            disc.Revision is 0 ? Strings.BaseDefaultName : Strings.BaseDefaultNameWithRevision,
            title ?? GetName(disc.Game), GetName(disc.Platform), GetName(disc.Region), disc.Revision);

    public static string Explain(UnreadableBaseReason reason) => reason switch
    {
        UnreadableBaseReason.Missing => Strings.UnreadableBaseMissing,
        UnreadableBaseReason.Damaged => Strings.UnreadableBaseDamaged,
        UnreadableBaseReason.NewerFormat => Strings.UnreadableBaseNewerFormat,
        UnreadableBaseReason.ReadFailed => Strings.UnreadableBaseReadFailed,
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    /// <summary>
    /// Fills in localized text.
    /// </summary>
    public static string Format(string format, params object[] values) => string.Format(CultureInfo.CurrentCulture, format, values);

    /// <summary>
    /// Writes a size the way Windows does, where a gigabyte is 1024 megabytes.
    /// </summary>
    public static string FormatSize(long bytes)
    {
        double megabytes = bytes / (1024.0 * 1024);
        (string format, double size) = megabytes < 1024
            ? (Strings.SizeMegabytes, Math.Ceiling(megabytes))
            : (Strings.SizeGigabytes, megabytes / 1024);
        return Format(format, size);
    }
}
