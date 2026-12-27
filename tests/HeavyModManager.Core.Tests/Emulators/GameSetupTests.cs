using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Emulators;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Tests.Emulators;

public sealed class GameSetupTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FromBase_DiscThatIsNotAKnownRelease_HasItsOwnSaves(bool isFromImage)
    {
        DiscId retailId = new(Game.Bfbb, Platform.GameCube, Region.Usa, 0, "GQPE78");
        Base mod = Base.Create("Mod", retailId, new([KeyValuePair.Create("files/a.bin", new ManifestEntry(default, 1))]), isFromImage: isFromImage);

        GameSetup setup = GameSetup.FromBase(mod);

        Assert.True(setup.HasOwnSaves);
        Assert.False(mod.HasAchievements());
        Assert.False(mod.IsOfficialRelease());
        Assert.Equal(isFromImage, setup.IsOriginalDisc);
    }
}
