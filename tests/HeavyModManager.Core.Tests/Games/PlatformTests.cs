using HeavyModManager.Core.Games;

namespace HeavyModManager.Core.Tests.Games;

public class PlatformTests
{
    [Theory]
    [InlineData(Platform.Unknown, 0)]
    [InlineData(Platform.GameCube, 1)]
    [InlineData(Platform.PlayStation2, 2)]
    [InlineData(Platform.Xbox, 3)]
    public void Value_OfEachPlatform_MatchesV1ModJson(Platform platform, int v1Value) => Assert.Equal(v1Value, (int)platform);
}
