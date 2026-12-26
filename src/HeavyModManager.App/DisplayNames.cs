using HeavyModManager.App.Lang;
using HeavyModManager.Core.Games;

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
}
