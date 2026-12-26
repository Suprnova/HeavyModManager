using HeavyModManager.Core.Games;

namespace HeavyModManager.App.Tests;

public class DisplayNamesTests
{
    [Theory]
    [InlineData(Game.Scooby, "Night of 100 Frights")]
    [InlineData(Game.Bfbb, "Battle for Bikini Bottom")]
    [InlineData(Game.Movie, "The SpongeBob SquarePants Movie")]
    [InlineData(Game.Incredibles, "The Incredibles")]
    [InlineData(Game.Underminer, "Rise of the Underminer")]
    [InlineData(Game.RatProto, "Ratatouille (Prototype)")]
    public void GetName_KnownGame_ReturnsItsName(Game game, string name) =>
        Assert.Equal(name, DisplayNames.GetName(game));

    [Fact]
    public void GetName_UnknownGame_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayNames.GetName(Game.Unknown));

    [Theory]
    [InlineData(Platform.GameCube, "GameCube")]
    [InlineData(Platform.PlayStation2, "PlayStation 2")]
    [InlineData(Platform.Xbox, "Xbox")]
    public void GetName_KnownPlatform_ReturnsItsName(Platform platform, string name) =>
        Assert.Equal(name, DisplayNames.GetName(platform));

    [Fact]
    public void GetName_UnknownPlatform_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayNames.GetName(Platform.Unknown));
}
