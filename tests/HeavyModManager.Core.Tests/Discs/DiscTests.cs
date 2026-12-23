using HeavyModManager.Core.Discs;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using System.Security.Cryptography;

namespace HeavyModManager.Core.Tests.Discs;

public sealed class DiscTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly GameCubeImage image = new(
        ("boot.HIP", [1, 2, 3], 0),
        ("b1", null, 6),
        ("b101.HIP", [4, 5], 0),
        ("empty", null, 5),
        ("b101.HOP", [6], 0),
        ("sb.ini", [], 0));

    private string ImagePath => Path.Combine(folder.FullPath, "game.iso");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void Open_Image_ListsEveryFileInItsFolder()
    {
        using GameCubeDisc disc = OpenImage();

        Assert.Equal(
            [
                ("sys/boot.bin", 0x440),
                ("sys/bi2.bin", 0x2000),
                ("sys/apploader.img", 0x60),
                ("sys/main.dol", GameCubeImage.DolSize),
                ("sys/fst.bin", disc.Files[4].Size),
                ("files/boot.HIP", 3),
                ("files/b1/b101.HIP", 2),
                ("files/b1/b101.HOP", 1),
                ("files/sb.ini", 0),
            ],
            disc.Files.Select(file => (file.Path, file.Size)));
    }

    [Fact]
    public async Task OpenRead_ImageFiles_ReturnsTheirContents()
    {
        using GameCubeDisc disc = OpenImage();

        Assert.Equal([1, 2, 3], await ReadAsync(disc, "files/boot.HIP"));
        Assert.Equal([4, 5], await ReadAsync(disc, "files/b1/b101.HIP"));
        Assert.Empty(await ReadAsync(disc, "files/sb.ini"));
        Assert.Equal(image.ToArray()[GameCubeImage.DolOffset..(GameCubeImage.DolOffset + GameCubeImage.DolSize)], await ReadAsync(disc, "sys/main.dol"));
    }

    [Theory]
    [InlineData("GIHE78", 0, Game.Scooby, Region.Usa)]
    [InlineData("GIHF78", 0, Game.Scooby, Region.France)]
    [InlineData("GQPE78", 0, Game.Bfbb, Region.Usa)]
    [InlineData("GQPP78", 0, Game.Bfbb, Region.Europe)]
    [InlineData("GGVE78", 0, Game.Movie, Region.Usa)]
    [InlineData("GGVX78", 0, Game.Movie, Region.Europe)]
    [InlineData("GICD78", 0, Game.Incredibles, Region.Germany)]
    [InlineData("GICH78", 0, Game.Incredibles, Region.Netherlands)]
    [InlineData("GICJG9", 0, Game.Incredibles, Region.Japan)]
    [InlineData("GIQY78", 0, Game.Underminer, Region.Europe)]
    [InlineData("GIQJ8P", 0, Game.Underminer, Region.Japan)]
    [InlineData("RELSAB", 0, Game.RatProto, Region.Usa)]
    [InlineData("GU3X78", 0, Game.Movie, Region.Europe)]
    [InlineData("GU3X78", 1, Game.Unknown, Region.Europe)]
    [InlineData("GU4Y78", 0, Game.Movie, Region.Europe)]
    [InlineData("GU4Y78", 1, Game.Bfbb, Region.Europe)]
    [InlineData("GALE01", 0, Game.Unknown, Region.Usa)]
    [InlineData("GQP?78", 0, Game.Bfbb, Region.Unknown)]
    public void Id_GameCubeHeader_IsRecognised(string rawId, byte discNumber, Game game, Region region)
    {
        image.WriteId(rawId, discNumber, revision: 1);

        using GameCubeDisc disc = OpenImage();

        Assert.Equal(new(game, Platform.GameCube, region, 1, rawId), disc.Id);
    }

    [Theory]
    [InlineData(0x1C, 0u)]
    [InlineData(0x420, 0xFFFFFF00u)]
    [InlineData(0x424, 0xFFFFFF00u)]
    [InlineData(0x428, 0u)]
    [InlineData(0x428, 80u)]
    [InlineData(0x428, 0xFFFFFFFFu)]
    [InlineData(0x2454, 0xFFFFFFFFu)]
    [InlineData(GameCubeImage.DolOffset + 0x90, 0x7FFFFFFFu)]
    [InlineData(GameCubeImage.FileTableOffset + 8, 0xFFFFFFFFu)]
    [InlineData(GameCubeImage.FileTableOffset + 12, 0x02000000u)]
    [InlineData(GameCubeImage.FileTableOffset + 12, 0x00FFFFFFu)]
    [InlineData(GameCubeImage.FileTableOffset + 16, 0xFFFFFFFFu)]
    [InlineData(GameCubeImage.FileTableOffset + 20, 0xFFFFFFFFu)]
    [InlineData(GameCubeImage.FileTableOffset + 24 + 8, 2u)]
    [InlineData(GameCubeImage.FileTableOffset + 24 + 8, 8u)]
    [InlineData(GameCubeImage.FileTableOffset + 48 + 8, 7u)]
    public void Open_DamagedImage_ThrowsInvalidDataException(int offset, uint value)
    {
        image.Write(offset, value);

        Assert.Throws<InvalidDataException>(OpenImage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x43F)]
    [InlineData(0x4005)]
    public void Open_TruncatedImage_ThrowsInvalidDataException(int size)
    {
        File.WriteAllBytes(ImagePath, image.ToArray()[..size]);

        Assert.Throws<InvalidDataException>(() => GameCubeDisc.Open(ImagePath));
    }

    [Fact]
    public async Task Open_ExtractedFolder_MatchesTheImage()
    {
        using GameCubeDisc disc = OpenImage();
        using FolderDisc extracted = FolderDisc.Open(await ExtractAsync(disc));

        Assert.Equal(disc.Id, extracted.Id);
        Assert.Equal((await GetManifestAsync(disc)).Identity, (await GetManifestAsync(extracted)).Identity);
    }

    [Fact]
    public async Task Open_FolderWithPaddedExecutable_CutsThePadding()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        await File.AppendAllBytesAsync(Path.Combine(path, "sys", "main.dol"), new byte[0x20], TestContext.Current.CancellationToken);

        using FolderDisc extracted = FolderDisc.Open(path);

        Assert.Equal((await GetManifestAsync(disc)).Identity, (await GetManifestAsync(extracted)).Identity);
    }

    [Theory]
    [InlineData(0x80)]
    [InlineData(GameCubeImage.DolSize - 1)]
    public async Task Open_FolderWithIncompleteExecutable_ThrowsInvalidDataException(int size)
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        string dol = Path.Combine(path, "sys", "main.dol");
        await File.WriteAllBytesAsync(dol, image.ToArray()[GameCubeImage.DolOffset..(GameCubeImage.DolOffset + size)], TestContext.Current.CancellationToken);

        Assert.Throws<InvalidDataException>(() => FolderDisc.Open(path));
    }

    [Fact]
    public async Task Open_FolderWithOtherFilesBesideTheDisc_IgnoresThem()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        await File.WriteAllTextAsync(Path.Combine(path, "notes.txt"), "mine", TestContext.Current.CancellationToken);

        using FolderDisc extracted = FolderDisc.Open(path);

        Assert.Equal(disc.Files.Count, extracted.Files.Count);
    }

    [Fact]
    public void Open_FolderWithoutADisc_ThrowsInvalidDataException() =>
        Assert.Throws<InvalidDataException>(() => FolderDisc.Open(folder.FullPath));

    private GameCubeDisc OpenImage()
    {
        File.WriteAllBytes(ImagePath, image.ToArray());
        return GameCubeDisc.Open(ImagePath);
    }

    private async Task<string> ExtractAsync(GameCubeDisc disc)
    {
        string root = Path.Combine(folder.FullPath, "extracted");
        foreach (DiscFile file in disc.Files)
        {
            string path = Path.Combine(root, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, await ReadAsync(file), TestContext.Current.CancellationToken);
        }

        return root;
    }

    private static async Task<Manifest> GetManifestAsync(IDisc disc)
    {
        Dictionary<string, ManifestEntry> entries = [];
        foreach (DiscFile file in disc.Files)
            entries.Add(file.Path, new(new(SHA256.HashData(await ReadAsync(file))), file.Size));

        return new(entries);
    }

    private static Task<byte[]> ReadAsync(GameCubeDisc disc, string path) => ReadAsync(disc.Files.Single(file => file.Path == path));

    private static async Task<byte[]> ReadAsync(DiscFile file)
    {
        await using Stream stream = file.OpenRead();
        using MemoryStream contents = new();
        await stream.CopyToAsync(contents, TestContext.Current.CancellationToken);
        return contents.ToArray();
    }
}
