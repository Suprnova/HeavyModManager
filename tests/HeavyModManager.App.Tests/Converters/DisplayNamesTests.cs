using HeavyModManager.App.Converters;
using HeavyModManager.Core.Games;
using System.Globalization;

namespace HeavyModManager.App.Tests.Converters;

public class DisplayNamesTests
{
    [Theory]
    [InlineData(Game.Scooby, "Night of 100 Frights")]
    [InlineData(Game.Bfbb, "Battle for Bikini Bottom")]
    [InlineData(Game.Movie, "The SpongeBob SquarePants Movie")]
    [InlineData(Game.Incredibles, "The Incredibles")]
    [InlineData(Game.Underminer, "Rise of the Underminer")]
    [InlineData(Game.RatProto, "Ratatouille (Prototype)")]
    public void GameName_KnownGame_ReturnsItsName(Game game, string name) =>
        Assert.Equal(name, DisplayNames.GameName.Convert(game, typeof(string), null, CultureInfo.InvariantCulture));

    [Fact]
    public void GameName_UnknownGame_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayNames.GameName.Convert(Game.Unknown, typeof(string), null, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(Platform.GameCube, "GameCube")]
    [InlineData(Platform.PlayStation2, "PlayStation 2")]
    [InlineData(Platform.Xbox, "Xbox")]
    public void PlatformName_KnownPlatform_ReturnsItsName(Platform platform, string name) =>
        Assert.Equal(name, DisplayNames.PlatformName.Convert(platform, typeof(string), null, CultureInfo.InvariantCulture));

    [Fact]
    public void PlatformName_UnknownPlatform_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayNames.PlatformName.Convert(Platform.Unknown, typeof(string), null, CultureInfo.InvariantCulture));
}
