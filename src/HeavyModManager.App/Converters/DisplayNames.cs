using Avalonia.Data.Converters;
using HeavyModManager.App.Lang;
using HeavyModManager.Core.Games;

namespace HeavyModManager.App.Converters;

/// <summary>
/// Converts models to the localized names the UI shows for them.
/// </summary>
internal static class DisplayNames
{
    public static FuncValueConverter<Game, string> GameName { get; } = new(game => game switch
    {
        Game.Scooby => Strings.GameScooby,
        Game.Bfbb => Strings.GameBfbb,
        Game.Movie => Strings.GameMovie,
        Game.Incredibles => Strings.GameIncredibles,
        Game.Underminer => Strings.GameUnderminer,
        Game.RatProto => Strings.GameRatProto,
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    });

    public static FuncValueConverter<Platform, string> PlatformName { get; } = new(platform => platform switch
    {
        Platform.GameCube => Strings.PlatformGameCube,
        Platform.PlayStation2 => Strings.PlatformPlayStation2,
        Platform.Xbox => Strings.PlatformXbox,
        _ => throw new ArgumentOutOfRangeException(nameof(platform)),
    });
}
