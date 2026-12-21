using HeavyModManager.Core.Games;

namespace HeavyModManager.Core.Tests.Games;

public class GameTests
{
    [Theory]
    [InlineData(Game.Unknown, 0)]
    [InlineData(Game.Scooby, 1)]
    [InlineData(Game.Bfbb, 2)]
    [InlineData(Game.Movie, 3)]
    [InlineData(Game.Incredibles, 4)]
    [InlineData(Game.Underminer, 5)]
    [InlineData(Game.RatProto, 6)]
    public void Value_OfEachGame_MatchesV1ModJson(Game game, int v1Value) => Assert.Equal(v1Value, (int)game);
}
