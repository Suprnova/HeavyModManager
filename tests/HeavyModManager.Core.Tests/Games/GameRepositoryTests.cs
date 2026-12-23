using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests.Discs;

namespace HeavyModManager.Core.Tests.Games;

public sealed class GameRepositoryTests : IDisposable
{
    private const string NewerRecord = "{\"formatVersion\":2,\"game\":{}}";

    private readonly TempFolder folder = new();
    private readonly GameCubeImage image = new(("boot.HIP", [1, 2, 3], 0), ("b1", null, 4), ("b101.HIP", [4, 5], 0));
    private readonly ObjectStore store;
    private readonly GameRepository repository;

    public GameRepositoryTests()
    {
        store = new(DataFolder);
        repository = new(DataFolder, "about this folder\n");
    }

    private static GameCubeImage OtherImage => new(("boot.HIP", [9, 9, 9], 0), ("b1", null, 4), ("b101.HIP", [4, 5], 0));

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    private string ReadmePath => Path.Combine(DataFolder, "README.txt");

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

        Base modded = await ImportNewAsync(OtherImage);

        Assert.Equal(retail.Disc, modded.Disc);
        Assert.NotEqual(retail.Id, modded.Id);
        Assert.Equal(retail.Manifest.Entries.Count + 1, StoredObjects().Length);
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
        GameRepository full = new(data, "", _ => total - 5);

        ImportResult result = await full.ImportAsync(DiscPath("game.iso"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new NotEnoughSpace(5), result);
        Assert.False(Directory.Exists(Path.Combine(data, "objects")));
    }

    [Fact]
    public async Task ImportAsync_MissingFile_ThrowsFileNotFoundException() =>
        await Assert.ThrowsAsync<FileNotFoundException>(() => repository.ImportAsync(DiscPath("missing.iso"), cancellationToken: TestContext.Current.CancellationToken));

    [Fact]
    public async Task ImportAsync_NewDisc_MakesABrowsableFolderAndReadme()
    {
        Base imported = await ImportNewAsync(image);

        Assert.All(imported.Manifest.Entries, entry => Assert.Equal(entry.Value.Size, new FileInfo(Path.Combine(FolderPath(imported), entry.Key)).Length));
        Assert.Equal("about this folder" + Environment.NewLine, await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ImportAsync_SameDiscAfterItsFolderWasDeleted_MakesItAgain()
    {
        Base imported = await ImportNewAsync(image);
        Directory.Move(FolderPath(imported), Path.Combine(folder.FullPath, "gone"));

        Assert.IsType<AlreadyImported>(await ImportAsync(image));

        Assert.True(File.Exists(Path.Combine(FolderPath(imported), "files", "boot.HIP")));
    }

    [Fact]
    public async Task ImportAsync_FolderCannotBeMade_StillImports()
    {
        Directory.CreateDirectory(DataFolder);
        await File.WriteAllTextAsync(Path.Combine(DataFolder, "bases"), "in the way", TestContext.Current.CancellationToken);

        Assert.IsType<Imported>(await ImportAsync(image));

        Assert.Single(repository.Load().Bases);
    }

    [Fact]
    public async Task ImportAsync_ReadmeFromThePlayer_IsKept()
    {
        Directory.CreateDirectory(DataFolder);
        await File.WriteAllTextAsync(ReadmePath, "mine", TestContext.Current.CancellationToken);

        await ImportNewAsync(image);

        Assert.Equal("mine", await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ImportAsync_ReadmeThePlayerEdited_IsKept()
    {
        await ImportNewAsync(image);
        await File.AppendAllTextAsync(ReadmePath, "my notes", TestContext.Current.CancellationToken);
        string edited = await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken);

        await ImportNewAsync(OtherImage);

        Assert.Equal(edited, await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ImportAsync_ReadmeInAnotherLanguage_IsReplacedEveryTime()
    {
        await ImportNewAsync(image);

        foreach (string text in new[] { "lipu ni li toki e poki ni", "pri ĉi tiu dosierujo" })
        {
            GameRepository translated = new(DataFolder, text);
            await translated.ImportAsync(DiscPath("game.iso"), cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(text, await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task DeleteAsync_BaseWithThePlayersFiles_MovesThemToRecovered()
    {
        string[] recovered = ["", " (2)"];
        foreach (string suffix in recovered)
        {
            Base imported = await ImportNewAsync(image);
            await File.WriteAllTextAsync(Path.Combine(FolderPath(imported), "notes.txt"), "mine", TestContext.Current.CancellationToken);

            await repository.DeleteAsync(imported.Id, TestContext.Current.CancellationToken);

            string kept = Path.Combine(DataFolder, "recovered", imported.Id + suffix);
            Assert.Equal([Path.Combine(kept, "notes.txt")], Directory.GetFileSystemEntries(kept));
            Assert.False(Directory.Exists(FolderPath(imported)));
            Assert.Empty(repository.Load().Unreadable);
            Assert.Empty(StoredObjects());
        }
    }

    [Fact]
    public async Task DeleteAsync_BaseWithoutARecord_RemovesItsFolderAndObjects()
    {
        Base imported = await ImportNewAsync(image);
        File.Delete(RecordPath(imported));

        await repository.DeleteAsync(imported.Id, TestContext.Current.CancellationToken);

        Assert.False(Directory.Exists(FolderPath(imported)));
        Assert.Empty(StoredObjects());
    }

    [Fact]
    public async Task DeleteAsync_FileInUse_KeepsTheRecordForAnotherTry()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows stops a file in use from being deleted.");
        Base imported = await ImportNewAsync(image);
        using (new FileStream(Path.Combine(FolderPath(imported), "files", "boot.HIP"), FileMode.Open, FileAccess.Read, FileShare.Read))
            await Assert.ThrowsAnyAsync<IOException>(() => repository.DeleteAsync(imported.Id, TestContext.Current.CancellationToken));

        Assert.Equal([imported.Id], repository.Load().Bases.Select(found => found.Id));

        await repository.DeleteAsync(imported.Id, TestContext.Current.CancellationToken);
        Assert.Empty(StoredObjects());
    }

    [Fact]
    public async Task ImportAsync_RecordFromANewerVersion_IsLeftAlone()
    {
        Base imported = await ImportNewAsync(image);
        await File.WriteAllTextAsync(RecordPath(imported), NewerRecord, TestContext.Current.CancellationToken);

        Assert.IsType<NewerFormat>(await ImportAsync(image));

        Assert.Equal(NewerRecord, await ReadRecordAsync(imported));
    }

    [Fact]
    public void Load_NoDataFolder_ReturnsNothing()
    {
        BaseCatalog catalog = repository.Load();

        Assert.Empty(catalog.Bases);
        Assert.Empty(catalog.Unreadable);
        Assert.False(Directory.Exists(DataFolder));
    }

    [Fact]
    public async Task Load_SeveralBases_ReturnsThemSortedById()
    {
        Base retail = await ImportNewAsync(image);
        Base modded = await ImportNewAsync(OtherImage);

        BaseCatalog catalog = repository.Load();

        Assert.Equal(new[] { retail.Id, modded.Id }.Order(StringComparer.Ordinal), catalog.Bases.Select(found => found.Id));
        Assert.Equal(retail.Manifest.Identity, catalog.Bases.Single(found => found.Id == retail.Id).Manifest.Identity);
        Assert.Empty(catalog.Unreadable);
    }

    [Theory]
    [InlineData("", UnreadableBaseReason.Damaged)]
    [InlineData("null", UnreadableBaseReason.Damaged)]
    [InlineData("{\"formatVersion\":0}", UnreadableBaseReason.Damaged)]
    [InlineData(NewerRecord, UnreadableBaseReason.NewerFormat)]
    public async Task Load_UnusableRecord_ReportsWhyBesideTheOtherBases(string contents, UnreadableBaseReason reason)
    {
        Base broken = await ImportNewAsync(image);
        Base intact = await ImportNewAsync(OtherImage);
        await File.WriteAllTextAsync(RecordPath(broken), contents, TestContext.Current.CancellationToken);

        BaseCatalog catalog = repository.Load();

        Assert.Equal([intact.Id], catalog.Bases.Select(found => found.Id));
        Assert.Equal([new(broken.Id, reason)], catalog.Unreadable);
    }

    [Fact]
    public async Task Load_RecordUnderAnotherName_IsDamaged()
    {
        Base imported = await ImportNewAsync(image);
        File.Copy(RecordPath(imported), Path.Combine(DataFolder, "manifests", "bases", "copy.json"));

        Assert.Equal([new("copy", UnreadableBaseReason.Damaged)], repository.Load().Unreadable);
    }

    [Fact]
    public void Load_BaseFolderWithoutARecord_IsMissingItsRecord()
    {
        Directory.CreateDirectory(Path.Combine(DataFolder, "bases", "bfbb-gc-usa-3f9a12cd"));
        Directory.CreateDirectory(Path.Combine(DataFolder, "bases", "my notes"));

        Assert.Equal([new("bfbb-gc-usa-3f9a12cd", UnreadableBaseReason.Missing)], repository.Load().Unreadable);
    }

    [Fact]
    public async Task DeleteAsync_OneOfTwoBases_KeepsWhatTheOtherNeeds()
    {
        Base retail = await ImportNewAsync(image);
        Base modded = await ImportNewAsync(OtherImage);

        await repository.DeleteAsync(retail.Id, TestContext.Current.CancellationToken);

        Assert.Equal([modded.Id], repository.Load().Bases.Select(found => found.Id));
        Assert.Equal(ObjectPaths(modded), StoredObjects());
    }

    [Fact]
    public async Task DeleteAsync_LastBase_EmptiesTheStore()
    {
        Base imported = await ImportNewAsync(image);

        await repository.DeleteAsync(imported.Id, TestContext.Current.CancellationToken);

        Assert.Empty(repository.Load().Bases);
        Assert.Empty(StoredObjects());
    }

    [Theory]
    [InlineData("")]
    [InlineData(NewerRecord)]
    public async Task DeleteAsync_WhileAnotherBaseIsUnreadable_KeepsEveryObject(string contents)
    {
        Base broken = await ImportNewAsync(image);
        Base other = await ImportNewAsync(OtherImage);
        await File.WriteAllTextAsync(RecordPath(broken), contents, TestContext.Current.CancellationToken);
        string[] before = StoredObjects();

        await repository.DeleteAsync(other.Id, TestContext.Current.CancellationToken);

        Assert.False(File.Exists(RecordPath(other)));
        Assert.Equal(before, StoredObjects());
    }

    [Fact]
    public async Task DeleteAsync_UnreadableBase_LetsTheSweepRunAgain()
    {
        Base broken = await ImportNewAsync(image);
        Base other = await ImportNewAsync(OtherImage);
        await File.WriteAllTextAsync(RecordPath(broken), "", TestContext.Current.CancellationToken);

        await repository.DeleteAsync(broken.Id, TestContext.Current.CancellationToken);

        Assert.Equal(ObjectPaths(other), StoredObjects());
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../bases/other")]
    [InlineData("..\\other")]
    [InlineData("C:\\other")]
    public async Task DeleteAsync_NotAName_ThrowsArgumentException(string id) =>
        await Assert.ThrowsAsync<ArgumentException>(() => repository.DeleteAsync(id, TestContext.Current.CancellationToken));

    [Fact]
    public async Task CleanUpAsync_NoDataFolder_DoesNotCreateIt()
    {
        Assert.True(await repository.CleanUpAsync());

        Assert.False(Directory.Exists(DataFolder));
    }

    [Fact]
    public async Task CleanUpAsync_ReadmeInAnotherLanguage_IsReplaced()
    {
        await ImportNewAsync(image);
        GameRepository translated = new(DataFolder, "lipu ni li toki e poki ni");

        await translated.CleanUpAsync();

        Assert.Equal("lipu ni li toki e poki ni", await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CleanUpAsync_ReadmeThePlayerEdited_IsKept()
    {
        await ImportNewAsync(image);
        await File.WriteAllTextAsync(ReadmePath, "mine", TestContext.Current.CancellationToken);

        await repository.CleanUpAsync();

        Assert.Equal("mine", await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CleanUpAsync_ReadmeThePlayerDeleted_StaysDeleted()
    {
        await ImportNewAsync(image);
        File.Delete(ReadmePath);

        await repository.CleanUpAsync();

        Assert.False(File.Exists(ReadmePath));
    }

    [Fact]
    public async Task CleanUpAsync_ReadmeInUse_StillCleansUp()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows stops a file in use from being replaced.");
        Base imported = await ImportNewAsync(image);
        await store.AddAsync(new MemoryStream([7, 7, 7]), TestContext.Current.CancellationToken);
        GameRepository translated = new(DataFolder, "pri ĉi tiu dosierujo");
        using FileStream open = new(ReadmePath, FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.True(await translated.CleanUpAsync());

        Assert.Equal(ObjectPaths(imported), StoredObjects());
    }

    [Fact]
    public async Task CleanUpAsync_LeftoversOfACrash_AreDeleted()
    {
        Base imported = await ImportNewAsync(image);
        await store.AddAsync(new MemoryStream([7, 7, 7]), TestContext.Current.CancellationToken);
        string staged = new StagingFolder(DataFolder).GetNewPath();
        await File.WriteAllTextAsync(staged, "partial", TestContext.Current.CancellationToken);

        Assert.True(await repository.CleanUpAsync());

        Assert.False(File.Exists(staged));
        Assert.Equal(ObjectPaths(imported), StoredObjects());
    }

    [Fact]
    public async Task CleanUpAsync_FilesThatAreNotHmms_AreKept()
    {
        await ImportNewAsync(image);
        string[] files =
        [
            Path.Combine(DataFolder, "tmp", "notes.txt"),
            Path.Combine(ObjectsFolder, "notes.txt"),
            Path.Combine(ObjectsFolder, "ab", "notes.txt"),
        ];
        foreach (string file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, "mine", TestContext.Current.CancellationToken);
        }

        await repository.CleanUpAsync();

        Assert.All(files, file => Assert.True(File.Exists(file)));
    }

    [Fact]
    public async Task CleanUpAsync_DuringAnotherOperation_DeletesNothing()
    {
        string staged = new StagingFolder(DataFolder).GetNewPath();
        await File.WriteAllTextAsync(staged, "in use", TestContext.Current.CancellationToken);
        using DataFolderLock? held = DataFolderLock.TryAcquire(DataFolder);

        Assert.False(await repository.CleanUpAsync());

        Assert.True(File.Exists(staged));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CleanUpAsync_LostRecords_KeepsEveryObject(bool folderRemains)
    {
        Base imported = await ImportNewAsync(image);
        if (folderRemains)
        {
            File.Delete(RecordPath(imported));
        }
        else
        {
            Directory.Move(Path.Combine(DataFolder, "manifests"), Path.Combine(folder.FullPath, "lost"));
            Directory.Move(Path.Combine(DataFolder, "bases"), Path.Combine(folder.FullPath, "lost-bases"));
        }

        await repository.CleanUpAsync();

        Assert.Equal(ObjectPaths(imported), StoredObjects());
    }

    [Fact]
    public async Task CleanUpAsync_LockedRecord_KeepsEveryObject()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows stops a file in use from being read.");
        Base imported = await ImportNewAsync(image);
        using FileStream locked = new(RecordPath(imported), FileMode.Open, FileAccess.Read, FileShare.None);

        await repository.CleanUpAsync();

        Assert.Equal([new(imported.Id, UnreadableBaseReason.ReadFailed)], repository.Load().Unreadable);
        Assert.Equal(ObjectPaths(imported), StoredObjects());
    }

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

    private string FolderPath(Base value) => Path.Combine(DataFolder, "bases", value.Id);

    private string RecordPath(Base value) => Path.Combine(DataFolder, "manifests", "bases", $"{value.Id}.json");

    private Task<string> ReadRecordAsync(Base value) => File.ReadAllTextAsync(RecordPath(value), TestContext.Current.CancellationToken);

    private string[] StoredObjects() => [.. Directory.GetFiles(ObjectsFolder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    private IEnumerable<string> ObjectPaths(Base value) =>
        value.Manifest.Entries.Values.Select(entry => store.GetPath(entry.Hash)).Distinct().Order(StringComparer.Ordinal);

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
