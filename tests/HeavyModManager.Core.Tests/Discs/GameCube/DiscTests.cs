using HeavyModManager.Core.Discs;
using HeavyModManager.Core.Discs.GameCube;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using System.Diagnostics;
using System.Security.Cryptography;

namespace HeavyModManager.Core.Tests.Discs.GameCube;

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
    public void TryOpen_Image_ListsEveryFileInItsFolder()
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
    [InlineData("GQPZ78", 0, Game.Bfbb, Region.Unknown)]
    public void Id_GameCubeHeader_IsRecognised(string rawId, byte discNumber, Game game, Region region)
    {
        image.WriteId(rawId, discNumber, revision: 1);

        using GameCubeDisc disc = OpenImage();

        Assert.Equal(new(game, Platform.GameCube, region, 1, rawId), disc.Id);
    }

    [Theory]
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
    public void TryOpen_DamagedImage_ThrowsInvalidDataException(int offset, uint value)
    {
        image.Write(offset, value);

        Assert.Throws<InvalidDataException>(OpenImage);
    }

    [Theory]
    [InlineData("GQP/..")]
    [InlineData("GQPE\0\0")]
    [InlineData("gqpe78")]
    public void TryOpen_ImpossibleId_ThrowsInvalidDataException(string rawId)
    {
        image.WriteId(rawId);

        Assert.Throws<InvalidDataException>(OpenImage);
    }

    [Theory]
    [InlineData("../../evil.exe")]
    [InlineData("..\\evil.exe")]
    [InlineData("C:\\evil.exe")]
    [InlineData("/evil.exe")]
    [InlineData("boot.HIP:stream")]
    [InlineData("NUL")]
    [InlineData("")]
    public void TryOpen_UnsafeName_ThrowsInvalidDataException(string name)
    {
        Assert.Throws<InvalidDataException>(() => OpenImage(new((name, [1], 0))));
        Assert.Throws<InvalidDataException>(() => OpenImage(new((name, null, 3), ("boot.HIP", [1], 0))));
    }

    [Fact]
    public void TryOpen_EndlesslyNestedFolders_ThrowsInvalidDataException() =>
        Assert.Throws<InvalidDataException>(() => OpenImage(new([.. Enumerable.Repeat(("a", (byte[]?)null, 281), 280)])));

    [Fact]
    public void TryOpen_OverlappingFilesLargerThanTheImage_ThrowsInvalidDataException()
    {
        uint size = (uint)image.ToArray().Length;
        foreach (int entry in new[] { 1, 3 })
            image.Write(GameCubeImage.FileTableOffset + (entry * 12) + 4, 0).Write(GameCubeImage.FileTableOffset + (entry * 12) + 8, size);

        Assert.Throws<InvalidDataException>(OpenImage);
    }

    [Theory]
    [InlineData(0x20)]
    [InlineData(0x43F)]
    [InlineData(0x5005)]
    public void TryOpen_TruncatedImage_ThrowsInvalidDataException(int size)
    {
        File.WriteAllBytes(ImagePath, image.ToArray()[..size]);

        Assert.Throws<InvalidDataException>(() => GameCubeDisc.TryOpen(ImagePath));
    }

    [Fact]
    public async Task TryOpen_ExtractedFolder_MatchesTheImage()
    {
        using GameCubeDisc disc = OpenImage();
        using GameCubeFolder extracted = GameCubeFolder.TryOpen(await ExtractAsync(disc))!;

        Assert.Equal(disc.Id, extracted.Id);
        Assert.Equal((await GetManifestAsync(disc)).Identity, (await GetManifestAsync(extracted)).Identity);
    }

    [Fact]
    public async Task TryOpen_FolderWithPaddedExecutable_CutsThePadding()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        await File.AppendAllBytesAsync(Path.Combine(path, "sys", "main.dol"), new byte[0x20], TestContext.Current.CancellationToken);

        using GameCubeFolder extracted = GameCubeFolder.TryOpen(path)!;

        Assert.Equal((await GetManifestAsync(disc)).Identity, (await GetManifestAsync(extracted)).Identity);
    }

    [Theory]
    [InlineData(0x80)]
    [InlineData(GameCubeImage.DolSize - 1)]
    public async Task TryOpen_FolderWithIncompleteExecutable_ThrowsInvalidDataException(int size)
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        string dol = Path.Combine(path, "sys", "main.dol");
        await File.WriteAllBytesAsync(dol, image.ToArray()[GameCubeImage.DolOffset..(GameCubeImage.DolOffset + size)], TestContext.Current.CancellationToken);

        Assert.Throws<InvalidDataException>(() => GameCubeFolder.TryOpen(path));
    }

    [Fact]
    public async Task TryOpen_FolderWithOtherFilesBesideTheDisc_IgnoresThem()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        await File.WriteAllTextAsync(Path.Combine(path, "notes.txt"), "mine", TestContext.Current.CancellationToken);

        using GameCubeFolder extracted = GameCubeFolder.TryOpen(path)!;

        Assert.Equal(disc.Files.Count, extracted.Files.Count);
    }

    [Theory]
    [InlineData("files/link")]
    [InlineData("files")]
    public async Task TryOpen_FolderWithALink_ThrowsInvalidDataException(string link)
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        string target = Path.Combine(folder.FullPath, "private");
        Directory.Move(Path.Combine(path, "files"), target);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(path, link))!);
        await Links.CreateAsync(Path.GetFullPath(Path.Combine(path, link)), target);

        Assert.Throws<InvalidDataException>(() => GameCubeFolder.TryOpen(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TryOpen_SystemFolderIsALink_ThrowsInvalidDataException(bool targetExists)
    {
        string path = Path.Combine(folder.FullPath, "extracted");
        string target = Path.Combine(folder.FullPath, "private");
        Directory.CreateDirectory(path);
        Directory.CreateDirectory(target);
        await File.WriteAllBytesAsync(Path.Combine(target, "boot.bin"), new byte[GameCubeHeader.BootSize], TestContext.Current.CancellationToken);
        await Links.CreateAsync(Path.GetFullPath(Path.Combine(path, "sys")), target);
        if (!targetExists)
            Directory.Move(target, Path.Combine(folder.FullPath, "moved"));

        Assert.Throws<InvalidDataException>(() => GameCubeFolder.TryOpen(path));
    }

    [Fact]
    public async Task TryOpen_FolderWithOversizedHeader_ThrowsInvalidDataException()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        await File.AppendAllBytesAsync(Path.Combine(path, "sys", "boot.bin"), new byte[1], TestContext.Current.CancellationToken);

        Assert.Throws<InvalidDataException>(() => GameCubeFolder.TryOpen(path));
    }

    [Theory]
    [InlineData("sys/main.dol")]
    [InlineData("sys/fst.bin")]
    public async Task TryOpen_FolderWithoutASystemFile_ThrowsInvalidDataException(string file)
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        File.Delete(Path.Combine(path, file));

        Assert.Throws<InvalidDataException>(() => GameCubeFolder.TryOpen(path));
    }

    [Theory]
    [InlineData("sys/bi2.bin")]
    [InlineData("sys/main.dol")]
    [InlineData("sys/fst.bin")]
    public async Task TryOpen_FolderWithAnEmptySystemFile_ThrowsInvalidDataException(string file)
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        await File.WriteAllBytesAsync(Path.Combine(path, file), [], TestContext.Current.CancellationToken);

        Assert.Throws<InvalidDataException>(() => GameCubeFolder.TryOpen(path));
    }

    [Fact]
    public async Task OpenRead_PipeInAFolder_IsEmpty()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        await CreatePipeAsync(Path.Combine(path, "files", "pipe"));
        using GameCubeFolder extracted = GameCubeFolder.TryOpen(path)!;
        DiscFile pipe = extracted.Files.Single(file => file.Path is "files/pipe");

        Assert.Empty(await WithinTimeLimitAsync(() => ReadAsync(pipe)));
    }

    [Fact]
    public async Task TryOpen_ExecutableIsAPipe_ThrowsInvalidDataException()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        string dol = Path.Combine(path, "sys", "main.dol");
        File.Delete(dol);
        await CreatePipeAsync(dol);

        await Assert.ThrowsAsync<InvalidDataException>(() => WithinTimeLimitAsync(() => Task.FromResult(GameCubeFolder.TryOpen(path))));
    }

    [Fact]
    public async Task TryOpen_FolderWithoutGameFiles_ThrowsInvalidDataException()
    {
        using GameCubeDisc disc = OpenImage();
        string path = await ExtractAsync(disc);
        Directory.Move(Path.Combine(path, "files"), Path.Combine(folder.FullPath, "moved"));

        Assert.Throws<InvalidDataException>(() => GameCubeFolder.TryOpen(path));
    }

    [Fact]
    public void TryOpen_FolderWithoutADisc_ReturnsNull() => Assert.Null(GameCubeFolder.TryOpen(folder.FullPath));

    [Theory]
    [InlineData(0)]
    [InlineData(0x1F)]
    [InlineData(0x6000)]
    public void TryOpen_FileThatIsNotADisc_ReturnsNull(int size)
    {
        File.WriteAllBytes(ImagePath, new byte[size]);

        Assert.Null(GameCubeDisc.TryOpen(ImagePath));
    }

    private GameCubeDisc OpenImage() => OpenImage(image);

    private GameCubeDisc OpenImage(GameCubeImage contents)
    {
        File.WriteAllBytes(ImagePath, contents.ToArray());
        return GameCubeDisc.TryOpen(ImagePath)!;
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

    private static async Task CreatePipeAsync(string path)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no pipes in folders.");
        ProcessTextOutput result = await Process.RunAndCaptureTextAsync("mkfifo", [path], cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitStatus.ExitCode);
    }

    // Opening a pipe blocks its thread and can't be cancelled.
    private static Task<T> WithinTimeLimitAsync<T>(Func<Task<T>> action) =>
        Task.Run(action, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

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
