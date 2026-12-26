using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using System.Security.Cryptography;

namespace HeavyModManager.Core.Tests.Bases;

public class BaseCatalogTests
{
    [Fact]
    public void MeasureStorage_FilesInCommon_AreCountedOnceAndBelongToNoBase()
    {
        Base first = CreateBase(("shared", 'a', 100), ("own", 'b', 20), ("copy of own", 'b', 20));
        Base second = CreateBase(("shared", 'a', 100), ("own", 'c', 3));

        BaseStorage storage = new BaseCatalog([first, second], []).MeasureStorage()!;

        Assert.Equal(123, storage.TotalBytes);
        Assert.Equal((20, 3), (storage.OwnBytes[first.Id], storage.OwnBytes[second.Id]));
    }

    [Fact]
    public void MeasureStorage_EveryFileInCommon_LeavesNothingOfItsOwn()
    {
        Base all = CreateBase(("shared", 'a', 100), ("own", 'b', 20));
        Base part = CreateBase(("shared", 'a', 100));

        Assert.Equal(0, new BaseCatalog([all, part], []).MeasureStorage()!.OwnBytes[part.Id]);
    }

    [Fact]
    public void MeasureStorage_UnreadableBase_IsNotKnown() =>
        Assert.Null(new BaseCatalog([CreateBase(("own", 'a', 1))], [new("lost", UnreadableBaseReason.Missing)]).MeasureStorage());

    private static Base CreateBase(params (string Path, char Hash, long Size)[] files) =>
        Base.Create(
            "name",
            new(Game.Bfbb, Platform.GameCube, Region.Usa, 0, "GQPE78"),
            new(files.Select(file => KeyValuePair.Create(file.Path, new ManifestEntry(new ContentHash(SHA256.HashData([(byte)file.Hash])), file.Size)))));
}
