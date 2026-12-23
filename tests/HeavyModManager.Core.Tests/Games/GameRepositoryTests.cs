using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests.Discs;

namespace HeavyModManager.Core.Tests.Games;

public sealed class GameRepositoryTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly GameCubeImage image = new(("boot.HIP", [1, 2, 3], 0), ("b1", null, 4), ("b101.HIP", [4, 5], 0));
    private readonly ObjectStore store;
    private readonly GameRepository repository;

    public GameRepositoryTests()
    {
        store = new(DataFolder);
        repository = new(DataFolder);
    }

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    private string ObjectsFolder => Path.Combine(DataFolder, "objects");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task ImportAsync_NewDisc_StoresItsFilesAndRecord()
    {
        Base imported = await ImportNewAsync(image);

        Assert.Equal("game", imported.Name);
        Assert.Equal(new(Game.Bfbb, Platform.GameCube, Region.Usa, 0, "GQPE78"), imported.Disc);
        Assert.Equal($"bfbb-gc-usa-{imported.Manifest.Identity.ToString()[..8]}", imported.Id);
        Assert.Equal(7, imported.Manifest.Entries.Count);
        Assert.All(imported.Manifest.Entries.Values, entry => Assert.Equal(entry.Size, new FileInfo(store.GetPath(entry.Hash)).Length));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(store.GetPath(imported.Manifest.Entries["files/boot.HIP"].Hash), TestContext.Current.CancellationToken));
        Assert.StartsWith("{\"formatVersion\":1,\"base\":{\"id\":\"" + imported.Id, (await ReadRecordAsync(imported)).ReplaceLineEndings("").Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Path.Combine(DataFolder, "tmp")));
    }

    [Fact]
    public async Task ImportAsync_SameDiscTwice_ReturnsTheFirstBase()
    {
        Base first = await ImportNewAsync(image, "first.iso");

        ImportResult result = await ImportAsync(image, "second.iso");

        Base existing = Assert.IsType<AlreadyImported>(result).Base;
        Assert.Equal((first.Id, "first", first.Disc, first.Manifest.Identity), (existing.Id, existing.Name, existing.Disc, existing.Manifest.Identity));
    }

    [Fact]
    public async Task ImportAsync_ExtractedFolderOfAnImportedImage_IsAlreadyImported()
    {
        Base imported = await ImportNewAsync(image);
        string extracted = Path.Combine(folder.FullPath, "extracted");
        foreach ((string path, ManifestEntry entry) in imported.Manifest.Entries)
        {
            string file = Path.Combine(extracted, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, await File.ReadAllBytesAsync(store.GetPath(entry.Hash), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        }

        ImportResult result = await repository.ImportAsync(extracted, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(imported.Id, Assert.IsType<AlreadyImported>(result).Base.Id);
    }

    [Fact]
    public async Task ImportAsync_ModdedDiscWithARetailId_GetsItsOwnBaseAndSharesFiles()
    {
        Base retail = await ImportNewAsync(image);

        Base modded = await ImportNewAsync(new(("boot.HIP", [9, 9, 9], 0), ("b1", null, 4), ("b101.HIP", [4, 5], 0)));

        Assert.Equal(retail.Disc, modded.Disc);
        Assert.NotEqual(retail.Id, modded.Id);
        Assert.Equal(retail.Manifest.Entries.Count + 1, Directory.GetFiles(ObjectsFolder, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task ImportAsync_MissingObject_IsRestored()
    {
        Base imported = await ImportNewAsync(image);
        string missing = store.GetPath(imported.Manifest.Entries["files/boot.HIP"].Hash);
        File.Delete(missing);

        Assert.IsType<AlreadyImported>(await ImportAsync(image));

        Assert.True(File.Exists(missing));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"formatVersion\":1,\"base\":null}")]
    public async Task ImportAsync_UnreadableRecord_IsReplaced(string contents)
    {
        Base imported = await ImportNewAsync(image);
        string record = await ReadRecordAsync(imported);
        await File.WriteAllTextAsync(RecordPath(imported), contents, TestContext.Current.CancellationToken);

        Assert.IsType<Imported>(await ImportAsync(image));

        Assert.Equal(record, await ReadRecordAsync(imported));
    }

    [Fact]
    public async Task ImportAsync_IdOfADifferentBase_KeepsTheExistingRecord()
    {
        Base imported = await ImportNewAsync(image);
        string other = (await ReadRecordAsync(imported)).Replace("boot.HIP", "other.HIP", StringComparison.Ordinal);
        await File.WriteAllTextAsync(RecordPath(imported), other, TestContext.Current.CancellationToken);

        Assert.IsType<Damaged>(await ImportAsync(image));

        Assert.Equal(other, await ReadRecordAsync(imported));
    }

    [Fact]
    public async Task ImportAsync_CancelledPartway_LeavesNoBase()
    {
        using CancellationTokenSource cancellation = new();
        InlineProgress progress = new(report =>
        {
            if (report.CompletedBytes > 0)
                cancellation.Cancel();
        });
        await File.WriteAllBytesAsync(DiscPath("game.iso"), image.ToArray(), TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.ImportAsync(DiscPath("game.iso"), progress, cancellation.Token));

        AssertNoRecords();
        Assert.Empty(Directory.GetFiles(Path.Combine(DataFolder, "tmp")));
    }

    [Fact]
    public async Task ImportAsync_NewDisc_ReportsProgressFromStartToEnd()
    {
        List<ImportProgress> reports = [];

        Base imported = await ImportNewAsync(image, progress: new InlineProgress(reports.Add));

        long total = imported.Manifest.Entries.Values.Sum(entry => entry.Size);
        Assert.Equal(new(0, total), reports[0]);
        Assert.Equal(new(total, total), reports[^1]);
        Assert.Equal(reports.Count, reports.Select(report => report.CompletedBytes * 100 / total).Distinct().Count());
    }

    [Fact]
    public async Task ImportAsync_DataFolderLocked_WaitsForTheRelease()
    {
        Task<ImportResult> importing;
        using (DataFolderLock.TryAcquire(DataFolder))
        {
            importing = ImportAsync(image);
            await Task.Delay(100, TestContext.Current.CancellationToken);
            Assert.False(importing.IsCompleted);
            Assert.False(Directory.Exists(ObjectsFolder));
        }

        Assert.IsType<Imported>(await importing);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x6000)]
    public async Task ImportAsync_FileThatIsNotADisc_ReturnsUnsupportedFormat(int size)
    {
        await File.WriteAllBytesAsync(DiscPath("game.rvz"), new byte[size], TestContext.Current.CancellationToken);

        Assert.IsType<UnsupportedFormat>(await repository.ImportAsync(DiscPath("game.rvz"), cancellationToken: TestContext.Current.CancellationToken));
        AssertNothingStored();
    }

    [Fact]
    public async Task ImportAsync_FolderThatIsNotADisc_ReturnsUnsupportedFormat()
    {
        Assert.IsType<UnsupportedFormat>(await repository.ImportAsync(folder.FullPath, cancellationToken: TestContext.Current.CancellationToken));
        AssertNothingStored();
    }

    [Fact]
    public async Task ImportAsync_AnotherGame_ReturnsNotAGame()
    {
        Assert.IsType<NotAGame>(await ImportAsync(image.WriteId("GALE01")));
        AssertNothingStored();
    }

    [Theory]
    [InlineData("../evil.exe")]
    [InlineData("BOOT.hip")]
    public async Task ImportAsync_UnsafeOrConflictingName_ReturnsDamaged(string name)
    {
        Assert.IsType<Damaged>(await ImportAsync(new(("boot.HIP", [1], 0), (name, [2], 0))));
        AssertNothingStored();
    }

    [Fact]
    public async Task ImportAsync_NotEnoughSpace_ReturnsTheMissingBytes()
    {
        long total = (await ImportNewAsync(image)).Manifest.Entries.Values.Sum(entry => entry.Size);
        string data = Path.Combine(folder.FullPath, "full");
        GameRepository full = new(data, _ => total - 5);

        ImportResult result = await full.ImportAsync(DiscPath("game.iso"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new NotEnoughSpace(5), result);
        Assert.False(Directory.Exists(Path.Combine(data, "objects")));
    }

    [Fact]
    public async Task ImportAsync_MissingFile_ThrowsFileNotFoundException() =>
        await Assert.ThrowsAsync<FileNotFoundException>(() => repository.ImportAsync(DiscPath("missing.iso"), cancellationToken: TestContext.Current.CancellationToken));

    [Theory]
    [InlineData(Game.Scooby, Platform.PlayStation2, Region.Europe, "scooby-ps2-europe-")]
    [InlineData(Game.RatProto, Platform.GameCube, Region.Unknown, "ratproto-gc-unknown-")]
    [InlineData(Game.Underminer, Platform.Xbox, Region.Japan, "underminer-xbox-japan-")]
    public void Create_AnyDisc_BuildsTheIdFromItsHeaderAndFiles(Game game, Platform platform, Region region, string prefix)
    {
        Manifest manifest = new([]);

        Assert.Equal(prefix + "e3b0c442", Base.Create("name", new(game, platform, region, 0, "ID"), manifest).Id);
    }

    private async Task<Base> ImportNewAsync(GameCubeImage disc, string name = "game.iso", IProgress<ImportProgress>? progress = null) =>
        Assert.IsType<Imported>(await ImportAsync(disc, name, progress)).Base;

    private async Task<ImportResult> ImportAsync(GameCubeImage disc, string name = "game.iso", IProgress<ImportProgress>? progress = null)
    {
        await File.WriteAllBytesAsync(DiscPath(name), disc.ToArray(), TestContext.Current.CancellationToken);
        return await repository.ImportAsync(DiscPath(name), progress, TestContext.Current.CancellationToken);
    }

    private string DiscPath(string name) => Path.Combine(folder.FullPath, name);

    private string RecordPath(Base value) => Path.Combine(DataFolder, "manifests", "bases", $"{value.Id}.json");

    private Task<string> ReadRecordAsync(Base value) => File.ReadAllTextAsync(RecordPath(value), TestContext.Current.CancellationToken);

    private void AssertNoRecords() => Assert.False(Directory.Exists(Path.Combine(DataFolder, "manifests")));

    private void AssertNothingStored()
    {
        AssertNoRecords();
        Assert.False(Directory.Exists(ObjectsFolder));
    }

    // Progress<T> reports on another thread, after the import has moved on.
    private sealed class InlineProgress(Action<ImportProgress> report) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => report(value);
    }
}
