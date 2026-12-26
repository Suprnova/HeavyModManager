using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using System.Globalization;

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

    [Fact]
    public void GetName_EveryRegion_HasOne() =>
        Assert.All(Enum.GetValues<Region>(), region => Assert.NotEmpty(DisplayNames.GetName(region)));

    [Fact]
    public void Explain_EveryReason_IsExplained() =>
        Assert.All(Enum.GetValues<UnreadableBaseReason>(), reason => Assert.NotEmpty(DisplayNames.Explain(reason)));

    [Theory]
    [InlineData(0, "0 MB")]
    [InlineData(1, "1 MB")]
    [InlineData(1024L * 1024 * 1023, "1,023 MB")]
    [InlineData(1024L * 1024 * 1536, "1.50 GB")]
    public void FormatSize_Size_UsesTheLargestUnitThatFits(long bytes, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        Assert.Equal(expected, DisplayNames.FormatSize(bytes));
    }

    [Theory]
    [InlineData(null, 0, "Battle for Bikini Bottom (GameCube, USA)")]
    [InlineData("My Title", 0, "My Title (GameCube, USA)")]
    [InlineData("My Title", 1, "My Title (GameCube, USA, Rev 1)")]
    public void GetDefaultName_Disc_NamesARevisionOnlyAfterTheFirst(string? title, byte revision, string expected) =>
        Assert.Equal(expected, DisplayNames.GetDefaultName(title, new(Game.Bfbb, Platform.GameCube, Region.Usa, revision, "GQPE78")));
}
