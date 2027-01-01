using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests.Discs.GameCube;

namespace HeavyModManager.Core.Tests.Bases;

public sealed class BaseRepositoryTests : IDisposable
{
    private const string NewerRecord = "{\"formatVersion\":2,\"game\":{}}";

    private readonly TempFolder folder = new();
    private readonly GameCubeImage image = new(("boot.HIP", [1, 2, 3], 0), ("b1", null, 4), ("b101.HIP", [4, 5], 0));
    private readonly ObjectStore store;
    private readonly BaseRepository repository;

    public BaseRepositoryTests()
    {
        store = new(DataFolder);
        repository = new(DataFolder, "about this folder\n", GetName);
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

        Assert.Equal("Bfbb (Usa)", imported.Name);
        Assert.Equal("game.iso", imported.FileName);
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
        Assert.Equal((first.Id, "first.iso", first.Disc, first.Manifest.Identity), (existing.Id, existing.FileName, existing.Disc, existing.Manifest.Identity));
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
    public async Task ImportAsync_DiscWithABanner_IsNamedAfterIt()
    {
        byte[] banner = new byte[0x1960];
        "BNR1"u8.CopyTo(banner);
        "Battle for\nBikini Bottom"u8.CopyTo(banner.AsSpan(0x1860));

        Base imported = await ImportNewAsync(new(("opening.bnr", banner, 0)));

        Assert.Equal("Battle for Bikini Bottom (Usa)", imported.Name);
        Assert.Equal("Battle for Bikini Bottom (Usa)", Assert.Single(repository.Load().Bases).Name);
    }

    [Fact]
    public async Task ImportAsync_NameThatIsTaken_IsNumbered()
    {
        await ImportNewAsync(image);

        Assert.Equal("Bfbb (Usa) (1)", (await ImportNewAsync(OtherImage)).Name);
        Assert.Equal("Bfbb (Usa) (2)", (await ImportNewAsync(new(("boot.HIP", [7], 0)))).Name);
    }

    [Fact]
    public async Task RenameAsync_NewName_IsKeptWhenTheDiscIsImportedAgain()
    {
        Base imported = await ImportNewAsync(image);

        RenameResult result = await RenameAsync(imported, "  My Game ");

        Assert.Equal("My Game", Assert.IsType<Renamed>(result).Base.Name);
        Assert.Equal("My Game", Assert.IsType<AlreadyImported>(await ImportAsync(image)).Base.Name);
        Assert.Equal("My Game", Assert.Single(repository.Load().Bases).Name);
    }

    [Fact]
    public async Task RenameAsync_NameOfAnotherBase_IsRefused()
    {
        Base first = await ImportNewAsync(image);
        Base second = await ImportNewAsync(OtherImage);

        Assert.IsType<NameTaken>(await RenameAsync(second, first.Name.ToUpperInvariant()));

        Assert.Equal([first.Name, second.Name], repository.Load().Bases.Select(found => found.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task RenameAsync_OwnNameInAnotherCase_IsAllowed()
    {
        Base imported = await ImportNewAsync(image);

        Assert.Equal("BFBB (USA)", Assert.IsType<Renamed>(await RenameAsync(imported, "BFBB (USA)")).Base.Name);
    }

    [Fact]
    public async Task RenameAsync_LostRecord_SaysWhy()
    {
        Base imported = await ImportNewAsync(image);
        File.Delete(RecordPath(imported));

        Assert.Equal(new NotRenamed(UnreadableBaseReason.Missing), await RenameAsync(imported, "My Game"));
    }

    [Fact]
    public async Task ImportAsync_FolderOfABase_IsRefused()
    {
        Base imported = await ImportNewAsync(image);
        await ReplaceAsync(BootPath(imported), "damaged");

        Assert.IsType<OwnFolder>(await repository.ImportAsync(FolderPath(imported), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Single(repository.Load().Bases);
    }

    [Fact]
    public async Task ImportAsync_MissingObject_RepairsTheBase()
    {
        Base imported = await ImportNewAsync(image);
        File.Delete(BootObject(imported));
        Assert.True(repository.IsComplete(imported));
        File.Delete(BootPath(imported));
        Assert.False(repository.IsComplete(imported));

        Assert.Equal(imported.Id, Assert.IsType<Repaired>(await ImportAsync(image)).Base.Id);

        Assert.True(repository.IsComplete(imported));
        Assert.True(File.Exists(BootObject(imported)));
    }

    [Fact]
    public async Task RepairAsync_LostFile_TakesOnlyThatFromTheDisc()
    {
        Base imported = await ImportNewAsync(image);
        string[] objects = StoredObjects();
        LoseBoot(imported);
        GameCubeImage similar = new(("boot.HIP", [1, 2, 3], 0), ("b1", null, 4), ("b101.HIP", [8, 8], 0));

        Assert.Equal(imported.Id, Assert.IsType<Repaired>(await RepairAsync(imported, similar)).Base.Id);

        Assert.Equal(objects, StoredObjects());
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(BootPath(imported), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RepairAsync_DiscWithoutTheLostFile_ChangesNothing()
    {
        Base imported = await ImportNewAsync(image);
        LoseBoot(imported);
        string[] objects = StoredObjects();

        Assert.IsType<WrongDisc>(await RepairAsync(imported, OtherImage));
        Assert.IsType<WrongDisc>(await RepairAsync(imported, new(("boot.HIP", [1, 2, 3, 4], 0))));

        Assert.Equal(objects, StoredObjects());
        Assert.Equal(imported.Id, Assert.Single(repository.Load().Bases).Id);
        Assert.False(repository.IsComplete(imported));
    }

    [Fact]
    public async Task RepairAsync_DamagedRecord_NeedsTheSameDisc()
    {
        Base imported = await ImportNewAsync(image);
        await File.WriteAllTextAsync(RecordPath(imported), "broken", TestContext.Current.CancellationToken);
        string[] objects = StoredObjects();

        Assert.IsType<WrongDisc>(await RepairAsync(imported, OtherImage));
        Assert.Empty(repository.Load().Bases);
        Assert.Equal(objects, StoredObjects());

        Assert.IsType<Repaired>(await RepairAsync(imported, image));
        Assert.Equal(imported.Id, Assert.Single(repository.Load().Bases).Id);
    }

    [Fact]
    public async Task RepairAsync_DamagedRecordAndNoFreeSpace_NeedsNoneForIntactFiles()
    {
        Base imported = await ImportNewAsync(image);
        await File.WriteAllTextAsync(RecordPath(imported), "broken", TestContext.Current.CancellationToken);
        BaseRepository full = new(DataFolder, "", GetName, _ => 0);

        ImportResult result = await full.RepairAsync(imported.Id, DiscPath("game.iso"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.IsType<Repaired>(result);
        Assert.Equal(imported.Manifest.Identity, Assert.Single(repository.Load().Bases).Manifest.Identity);
    }

    [Fact]
    public async Task RepairAsync_DamagedRecordAndLostFile_NeedsSpaceOnlyForThatFile()
    {
        Base imported = await ImportNewAsync(image);
        await File.WriteAllTextAsync(RecordPath(imported), "broken", TestContext.Current.CancellationToken);
        File.Delete(LevelObject(imported));
        long free = 0;
        BaseRepository full = new(DataFolder, "", GetName, _ => free);

        Assert.Equal(new NotEnoughSpace(2), await full.RepairAsync(imported.Id, DiscPath("game.iso"), cancellationToken: TestContext.Current.CancellationToken));
        free = 2;
        Assert.IsType<Repaired>(await full.RepairAsync(imported.Id, DiscPath("game.iso"), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal([4, 5], await File.ReadAllBytesAsync(LevelObject(imported), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CheckAsync_LostFileThatAnotherBaseHas_IsRestoredFromItsFolder()
    {
        Base imported = await ImportNewAsync(image);
        Base other = await ImportNewAsync(OtherImage);
        File.Delete(LevelObject(imported));
        File.Delete(LevelPath(imported));
        Assert.True(repository.IsComplete(imported));

        await AssertCheckedAsync(imported, isThorough: false, recovered: [], lost: []);

        Assert.Equal([4, 5], await File.ReadAllBytesAsync(LevelPath(imported), TestContext.Current.CancellationToken));
        Assert.True(repository.IsComplete(other));
    }

    [Theory]
    [InlineData("")]
    [InlineData("files/b1")]
    public async Task CheckAsync_LostFileBehindALinkInAnotherBase_ChangesNothingOutside(string linkedFolder)
    {
        Base imported = await ImportNewAsync(image);
        Base other = await ImportNewAsync(OtherImage);
        File.Delete(LevelObject(imported));
        File.Delete(LevelPath(imported));
        string linked = Path.GetFullPath(Path.Combine(FolderPath(other), linkedFolder)).TrimEnd(Path.DirectorySeparatorChar);
        string outside = Path.Combine(folder.FullPath, "outside");
        Directory.Move(linked, outside);
        await Links.CreateAsync(linked, outside);
        File.Delete(LevelPath(other));
        await File.WriteAllTextAsync(LevelPath(other), "mine", TestContext.Current.CancellationToken);

        await AssertCheckedAsync(imported, isThorough: false, recovered: [], lost: ["files/b1/b101.HIP"]);

        Assert.Equal("mine", await File.ReadAllTextAsync(LevelPath(other), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CheckAndDeleteAsync_RecordNamedLikeAFolderOutside_ChangeNothingThere()
    {
        Base imported = await ImportNewAsync(image);
        Base fake = imported with { Id = "Documents" };
        await File.WriteAllTextAsync(RecordPath(fake), (await ReadRecordAsync(imported)).Replace(imported.Id, fake.Id, StringComparison.Ordinal), TestContext.Current.CancellationToken);
        string outside = Path.Combine(folder.FullPath, "outside");
        Directory.Move(Path.Combine(DataFolder, "bases"), outside);
        await Links.CreateAsync(Path.Combine(DataFolder, "bases"), outside);
        Directory.CreateDirectory(Path.GetDirectoryName(BootPath(fake))!);
        await File.WriteAllTextAsync(BootPath(fake), "mine", TestContext.Current.CancellationToken);

        Assert.Equal(new Unreadable(UnreadableBaseReason.Damaged), await repository.CheckAsync(fake.Id, cancellationToken: TestContext.Current.CancellationToken));
        await repository.DeleteAsync(fake.Id, TestContext.Current.CancellationToken);

        Assert.False(File.Exists(RecordPath(fake)));
        Assert.Equal("mine", await File.ReadAllTextAsync(BootPath(fake), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task VerifyAsync_DamagedFileThatBasesShare_IsLostAndRepairedForAllOfThem()
    {
        Base imported = await ImportNewAsync(image);
        Base other = await ImportNewAsync(OtherImage);
        ManifestEntry entry = imported.Manifest.Entries["files/b1/b101.HIP"];
        string[] links = [LevelPath(imported), LevelPath(other)];
        File.Delete(LevelObject(imported));
        await File.WriteAllBytesAsync(LevelObject(imported), [4, 9], TestContext.Current.CancellationToken);
        ObjectStore.Protect(LevelObject(imported), entry.Hash);
        foreach (string link in links)
        {
            File.Delete(link);
            new FileInfo(link).CreateAsHardLink(LevelObject(imported));
        }

        await AssertCheckedAsync(imported, isThorough: true, recovered: [Path.Combine(DataFolder, "recovered", imported.Id, "files", "b1", "b101.HIP")], lost: ["files/b1/b101.HIP"]);
        Assert.False(repository.IsComplete(imported));
        Assert.False(repository.IsComplete(other));
        Assert.True(File.Exists(Path.Combine(DataFolder, "recovered", other.Id, "files", "b1", "b101.HIP")));

        Assert.IsType<Repaired>(await RepairAsync(imported, image));
        Assert.True(repository.IsComplete(other));
        await AssertCheckedAsync(other, isThorough: true, recovered: [], lost: []);
    }

    [Fact]
    public async Task IsComplete_TruncatedObject_IsFalse()
    {
        Base imported = await ImportNewAsync(image);
        File.Delete(BootPath(imported));
        File.Delete(BootObject(imported));
        await File.WriteAllBytesAsync(BootObject(imported), [1], TestContext.Current.CancellationToken);

        Assert.False(repository.IsComplete(imported));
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

        Assert.IsType<Repaired>(await ImportAsync(image));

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
    public async Task ImportAsync_CancelledDuringLargeFiles_LeavesNoStagedFiles()
    {
        using CancellationTokenSource cancellation = new();
        InlineProgress progress = new(report =>
        {
            if (report.CompletedBytes > report.TotalBytes / 4)
                cancellation.Cancel();
        });
        GameCubeImage disc = new([.. Enumerable.Range(1, 8).Select(number => ($"{number}.HIP", (byte[]?)Enumerable.Repeat((byte)number, 3 * 1024 * 1024).ToArray(), 0))]);
        await File.WriteAllBytesAsync(DiscPath("game.iso"), disc.ToArray(), TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.ImportAsync(DiscPath("game.iso"), progress, cancellation.Token));

        AssertNoRecords();
        Assert.Empty(Directory.GetFiles(Path.Combine(DataFolder, "tmp")));
    }

    [Fact]
    public async Task ImportAsync_ManyIdenticalFiles_SharesOneObject()
    {
        string[] names = [.. Enumerable.Range(0, 64).Select(number => $"{number}.HIP")];

        Base imported = await ImportNewAsync(new([.. names.Select(name => (name, (byte[]?)[6, 7, 8], 0))]));

        ManifestEntry entry = Assert.Single(names.Select(name => imported.Manifest.Entries[$"files/{name}"]).Distinct());
        Assert.Equal([6, 7, 8], await File.ReadAllBytesAsync(store.GetPath(entry.Hash), TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(Path.Combine(DataFolder, "tmp")));
    }

    [Fact]
    public async Task ImportAsync_NewDisc_ReportsProgressFromStartToEnd()
    {
        List<FileProgress> reports = [];

        Base imported = await ImportNewAsync(image, progress: new InlineProgress(reports.Add));

        long total = imported.Manifest.Entries.Values.Sum(entry => entry.Size);
        Assert.Equal(new(0, total), reports[0]);
        Assert.Equal(new(total, total), reports[^1]);
        Assert.Equal(reports.Count, reports.Select(report => report.CompletedBytes * 100 / total).Distinct().Count());
    }

    [Fact]
    public async Task ImportAsync_LargeFile_ReportsProgressPartway()
    {
        List<FileProgress> reports = [];

        Base imported = await ImportNewAsync(new(("big.HIP", new byte[8 * 1024 * 1024], 0)), progress: new InlineProgress(reports.Add));

        Assert.True(reports.Count > imported.Manifest.Entries.Count);
        Assert.Contains(reports, report => report.CompletedBytes > report.TotalBytes / 4 && report.CompletedBytes < report.TotalBytes / 2);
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
        BaseRepository full = new(data, "", GetName, _ => total - 5);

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
            BaseRepository translated = new(DataFolder, text, GetName);
            await translated.ImportAsync(DiscPath("game.iso"), cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(text, await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task DeleteAsync_BaseWithThePlayersFiles_MovesThemToRecovered()
    {
        string[] names = ["notes.txt", "notes (2).txt"];
        for (int kept = 1; kept <= names.Length; kept++)
        {
            Base imported = await ImportNewAsync(image);
            await File.WriteAllTextAsync(Path.Combine(FolderPath(imported), "files", "notes.txt"), $"mine {kept}", TestContext.Current.CancellationToken);

            await repository.DeleteAsync(imported.Id, TestContext.Current.CancellationToken);

            string recovered = Path.Combine(DataFolder, "recovered");
            string files = Path.Combine(recovered, imported.Id, "files");
            Assert.Equal(names.Take(kept).Select(name => Path.Combine(files, name)).Order(), Directory.GetFiles(recovered, "*", SearchOption.AllDirectories).Order());
            Assert.Equal($"mine {kept}", await File.ReadAllTextAsync(Path.Combine(files, names[kept - 1]), TestContext.Current.CancellationToken));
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

    [Theory]
    [InlineData("AB")]
    [InlineData("gqpe78")]
    [InlineData("../../marker")]
    [InlineData("//server/share/x")]
    public async Task Load_RecordWithAnImpossibleDiscId_IsDamagedUntilTheDiscIsImported(string rawId)
    {
        Base imported = await ImportNewAsync(image);
        string record = await ReadRecordAsync(imported);
        await File.WriteAllTextAsync(RecordPath(imported), record.Replace(imported.Disc.RawId, rawId, StringComparison.Ordinal), TestContext.Current.CancellationToken);

        Assert.Equal([new(imported.Id, UnreadableBaseReason.Damaged)], repository.Load().Unreadable);
        Assert.IsType<Repaired>(await ImportAsync(image));
        Assert.Equal(imported.Disc, Assert.Single(repository.Load().Bases).Disc);
    }

    [Fact]
    public async Task Load_RecordUnderAnotherName_IsDamaged()
    {
        Base imported = await ImportNewAsync(image);
        File.Copy(RecordPath(imported), Path.Combine(DataFolder, "manifests", "bases", "copy.json"));

        Assert.Equal([new("copy", UnreadableBaseReason.Damaged)], repository.Load().Unreadable);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("copy ")]
    public async Task Load_RecordWhoseNameIsNotAFolderName_IsSkipped(string id)
    {
        Base imported = await ImportNewAsync(image);
        string record = await ReadRecordAsync(imported);
        await File.WriteAllTextAsync(RecordPath(imported with { Id = id }), record.Replace(imported.Id, id, StringComparison.Ordinal), TestContext.Current.CancellationToken);

        BaseCatalog catalog = repository.Load();

        Assert.Equal([imported.Id], catalog.Bases.Select(found => found.Id));
        Assert.Empty(catalog.Unreadable);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckAsync_IntactBase_FindsNothing(bool isThorough)
    {
        Base imported = await ImportNewAsync(image);

        await AssertCheckedAsync(imported, isThorough, recovered: [], lost: []);

        Assert.False(Directory.Exists(Path.Combine(DataFolder, "recovered")));
    }

    [Fact]
    public async Task CheckAsync_ChangedFile_IsMovedToRecoveredAndReplaced()
    {
        Base imported = await ImportNewAsync(image);
        await ReplaceAsync(BootPath(imported), "my edit");

        await AssertCheckedAsync(imported, isThorough: false, recovered: [Path.Combine(DataFolder, "recovered", imported.Id, "files", "boot.HIP")], lost: []);

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(BootPath(imported), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CheckAsync_FileChangedAgain_KeepsBothChanges()
    {
        Base imported = await ImportNewAsync(image);
        string[] names = ["boot.HIP", "boot (2).HIP", "boot (3).HIP"];
        foreach (string name in names)
        {
            await ReplaceAsync(BootPath(imported), name);
            string kept = Path.Combine(DataFolder, "recovered", imported.Id, "files", name);

            await AssertCheckedAsync(imported, isThorough: false, recovered: [kept], lost: []);

            Assert.Equal(name, await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task CheckAsync_WholeFolderGone_ReportsItUntilToldToRestoreIt()
    {
        Base imported = await ImportNewAsync(image);
        string[] objects = StoredObjects();
        Directory.Move(FolderPath(imported), Path.Combine(folder.FullPath, "gone"));

        Assert.IsType<FolderDeleted>(await repository.CheckAsync(imported.Id, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(FolderPath(imported)));
        Assert.Single(repository.Load().Bases);
        Assert.Equal(objects, StoredObjects());

        Assert.IsType<Checked>(await repository.CheckAsync(imported.Id, restoreFolder: true, TestContext.Current.CancellationToken));
        Assert.True(File.Exists(BootPath(imported)));
    }

    [Fact]
    public async Task CheckAsync_EveryObjectGone_RestoresThemFromTheFolder()
    {
        Base imported = await ImportNewAsync(image);
        string[] objects = StoredObjects();
        Directory.Move(ObjectsFolder, Path.Combine(folder.FullPath, "gone"));

        await AssertCheckedAsync(imported, isThorough: false, recovered: [], lost: []);

        Assert.Equal(objects, StoredObjects());
    }

    [Fact]
    public async Task CheckAsync_ObjectGoneAndItsLinkChanged_IsLostUntilTheDiscIsImported()
    {
        Base imported = await ImportNewAsync(image);
        File.Delete(BootObject(imported));
        await ReplaceAsync(BootPath(imported), "my edit");

        await AssertCheckedAsync(imported, isThorough: false, recovered: [Path.Combine(DataFolder, "recovered", imported.Id, "files", "boot.HIP")], lost: ["files/boot.HIP"]);
        Assert.False(File.Exists(BootPath(imported)));

        Assert.IsType<Repaired>(await ImportAsync(image));
        await AssertCheckedAsync(imported, isThorough: true, recovered: [], lost: []);
    }

    [Fact]
    public async Task VerifyAsync_DamageThatLooksIntact_IsFoundWhereTheQuickCheckCannot()
    {
        Base imported = await ImportNewAsync(image);
        ManifestEntry entry = imported.Manifest.Entries["files/boot.HIP"];
        File.Delete(BootPath(imported));
        File.Delete(BootObject(imported));
        await File.WriteAllBytesAsync(BootObject(imported), [1, 2, 9], TestContext.Current.CancellationToken);
        ObjectStore.Protect(BootObject(imported), entry.Hash);
        new FileInfo(BootPath(imported)).CreateAsHardLink(BootObject(imported));

        await AssertCheckedAsync(imported, isThorough: false, recovered: [], lost: []);
        await AssertCheckedAsync(imported, isThorough: true, recovered: [Path.Combine(DataFolder, "recovered", imported.Id, "files", "boot.HIP")], lost: ["files/boot.HIP"]);

        await ImportAsync(image);
        await AssertCheckedAsync(imported, isThorough: true, recovered: [], lost: []);
    }

    [Fact]
    public async Task VerifyAsync_DataFolderCopiedByHand_ProtectsTheObjectsAgain()
    {
        Base imported = await ImportNewAsync(image);
        byte[] contents = await File.ReadAllBytesAsync(BootObject(imported), TestContext.Current.CancellationToken);
        File.Delete(BootObject(imported));
        await File.WriteAllBytesAsync(BootObject(imported), contents, TestContext.Current.CancellationToken);

        await AssertCheckedAsync(imported, isThorough: true, recovered: [], lost: []);

        Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(BootObject(imported), "edited"));
    }

    [Fact]
    public async Task VerifyAsync_IntactBase_ReportsProgressFromStartToEnd()
    {
        Base imported = await ImportNewAsync(image);
        List<FileProgress> reports = [];

        await repository.VerifyAsync(imported.Id, progress: new InlineProgress(reports.Add), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, reports[0].CompletedBytes);
        Assert.Equal(reports[^1].TotalBytes, reports[^1].CompletedBytes);
    }

    [Fact]
    public async Task VerifyAsync_MissingLink_IsRestoredBeforeProgressEnds()
    {
        Base imported = await ImportNewAsync(image);
        string last = Path.Combine(DataFolder, "bases", imported.Id, imported.Manifest.Entries.Keys.Last());
        File.Delete(last);
        List<bool> restoredAtEnd = [];

        await repository.VerifyAsync(
            imported.Id,
            progress: new InlineProgress(report =>
            {
                if (report.CompletedBytes == report.TotalBytes)
                    restoredAtEnd.Add(File.Exists(last));
            }),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([true], restoredAtEnd);
    }

    [Theory]
    [InlineData("", UnreadableBaseReason.Damaged)]
    [InlineData(NewerRecord, UnreadableBaseReason.NewerFormat)]
    [InlineData(null, UnreadableBaseReason.Missing)]
    public async Task CheckAsync_UnusableRecord_ChangesNothing(string? contents, UnreadableBaseReason reason)
    {
        Base imported = await ImportNewAsync(image);
        await ReplaceAsync(BootPath(imported), "my edit");
        File.Delete(RecordPath(imported));
        if (contents is not null)
            await File.WriteAllTextAsync(RecordPath(imported), contents, TestContext.Current.CancellationToken);

        Assert.Equal(new Unreadable(reason), await repository.CheckAsync(imported.Id, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("my edit", await File.ReadAllTextAsync(BootPath(imported), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CheckAsync_NotAName_ThrowsArgumentException() =>
        await Assert.ThrowsAsync<ArgumentException>(() => repository.CheckAsync("../bases", cancellationToken: TestContext.Current.CancellationToken));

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
        BaseRepository translated = new(DataFolder, "lipu ni li toki e poki ni", GetName);

        await translated.CleanUpAsync();

        Assert.Equal("lipu ni li toki e poki ni", await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(-14)]
    [InlineData(14)]
    public async Task CleanUpAsync_ReadmeWithAShiftedTime_IsStillReplaced(int hours)
    {
        await ImportNewAsync(image);
        File.SetLastWriteTimeUtc(ReadmePath, File.GetLastWriteTimeUtc(ReadmePath).AddHours(hours));
        BaseRepository translated = new(DataFolder, "pri ĉi tiu dosierujo", GetName);

        await translated.CleanUpAsync();

        Assert.Equal("pri ĉi tiu dosierujo", await File.ReadAllTextAsync(ReadmePath, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(-3600)]
    [InlineData(3)]
    public async Task CheckAsync_ShiftedTimes_AreCorrectedWithoutTouchingAnythingElse(int seconds)
    {
        Base imported = await ImportNewAsync(image);
        Dictionary<string, DateTime> times = StoredObjects().ToDictionary(file => file, File.GetLastWriteTimeUtc);
        foreach ((string file, DateTime time) in times)
            File.SetLastWriteTimeUtc(file, time.AddSeconds(seconds));

        await AssertCheckedAsync(imported, isThorough: false, recovered: [], lost: []);

        Assert.All(times, file => Assert.Equal(file.Value, File.GetLastWriteTimeUtc(file.Key)));
        Assert.All(imported.Manifest.Entries, entry => Assert.True(ObjectStore.LooksIntact(new(Path.Combine(FolderPath(imported), entry.Key)), entry.Value)));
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
        BaseRepository translated = new(DataFolder, "pri ĉi tiu dosierujo", GetName);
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

        Assert.Equal(prefix + "e3b0c442", Base.Create("name", new(game, platform, region, 0, "RELSAB"), manifest).Id);
    }

    private static string GetName(string? title, DiscId disc) => $"{title ?? disc.Game.ToString()} ({disc.Region})";

    private async Task<Base> ImportNewAsync(GameCubeImage disc, string name = "game.iso", IProgress<FileProgress>? progress = null) =>
        Assert.IsType<Imported>(await ImportAsync(disc, name, progress)).Base;

    private async Task<ImportResult> ImportAsync(GameCubeImage disc, string name = "game.iso", IProgress<FileProgress>? progress = null)
    {
        await File.WriteAllBytesAsync(DiscPath(name), disc.ToArray(), TestContext.Current.CancellationToken);
        return await repository.ImportAsync(DiscPath(name), progress, TestContext.Current.CancellationToken);
    }

    private Task<RenameResult> RenameAsync(Base value, string name) => repository.RenameAsync(value.Id, name, TestContext.Current.CancellationToken);

    private async Task AssertCheckedAsync(Base value, bool isThorough, string[] recovered, string[] lost)
    {
        BaseCheckResult result = isThorough
            ? await repository.VerifyAsync(value.Id, cancellationToken: TestContext.Current.CancellationToken)
            : await repository.CheckAsync(value.Id, cancellationToken: TestContext.Current.CancellationToken);

        Checked found = Assert.IsType<Checked>(result);
        Assert.Equal(recovered, found.RecoveredFiles);
        Assert.Equal(lost, found.LostFiles);
    }

    private async Task<ImportResult> RepairAsync(Base value, GameCubeImage disc)
    {
        await File.WriteAllBytesAsync(DiscPath("repair.iso"), disc.ToArray(), TestContext.Current.CancellationToken);
        return await repository.RepairAsync(value.Id, DiscPath("repair.iso"), cancellationToken: TestContext.Current.CancellationToken);
    }

    private void LoseBoot(Base value)
    {
        File.Delete(BootObject(value));
        File.Delete(BootPath(value));
    }

    // As an editor that saves a new file in place of the old one.
    private static async Task ReplaceAsync(string path, string contents)
    {
        File.Delete(path);
        await File.WriteAllTextAsync(path, contents, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ImportAsync_ImageSetsIsFromImage_AndFolderDoesNot()
    {
        Base fromImage = await ImportNewAsync(image, "disc.iso");
        string extracted = await ExtractToAsync(fromImage, "extracted-new");
        await repository.DeleteAsync(fromImage.Id, TestContext.Current.CancellationToken);

        Base fromFolder = Assert.IsType<Imported>(await repository.ImportAsync(extracted, cancellationToken: TestContext.Current.CancellationToken)).Base;

        Assert.True(fromImage.IsFromImage);
        Assert.False(fromFolder.IsFromImage);
    }

    [Fact]
    public async Task ImportAsync_FolderBaseReimportedFromImage_UpdatesIsFromImageAndKeepsNameAndFileName()
    {
        Base seed = await ImportNewAsync(image, "seed.iso");
        string extracted = await ExtractToAsync(seed, "my-folder");
        await repository.DeleteAsync(seed.Id, TestContext.Current.CancellationToken);

        Base fromFolder = Assert.IsType<Imported>(await repository.ImportAsync(extracted, cancellationToken: TestContext.Current.CancellationToken)).Base;
        Base renamed = Assert.IsType<Renamed>(await RenameAsync(fromFolder, "Custom Name")).Base;

        AlreadyImported reimported = Assert.IsType<AlreadyImported>(await ImportAsync(image, "other.iso"));

        Assert.True(reimported.Base.IsFromImage);
        Assert.Equal("Custom Name", reimported.Base.Name);
        Assert.Equal("my-folder", reimported.Base.FileName);
        Assert.True(Assert.Single(repository.Load().Bases).IsFromImage);

        // Re-importing from a folder never clears IsFromImage.
        AlreadyImported fromFolderAgain = Assert.IsType<AlreadyImported>(await repository.ImportAsync(extracted, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(fromFolderAgain.Base.IsFromImage);
        Assert.True(Assert.Single(repository.Load().Bases).IsFromImage);
        Assert.Equal(renamed.Id, fromFolderAgain.Base.Id);
    }

    [Fact]
    public async Task ImportAsync_DamagedFolderBaseReimportedFromImage_ReturnsRepairedWithIsFromImage()
    {
        Base seed = await ImportNewAsync(image, "seed.iso");
        string extracted = await ExtractToAsync(seed, "folder-damaged");
        await repository.DeleteAsync(seed.Id, TestContext.Current.CancellationToken);

        Base fromFolder = Assert.IsType<Imported>(await repository.ImportAsync(extracted, cancellationToken: TestContext.Current.CancellationToken)).Base;
        LoseBoot(fromFolder);

        Repaired repaired = Assert.IsType<Repaired>(await ImportAsync(image, "disc.iso"));

        Assert.True(repaired.Base.IsFromImage);
        Assert.Equal("folder-damaged", repaired.Base.FileName);
        Assert.True(Assert.Single(repository.Load().Bases).IsFromImage);
    }

    [Fact]
    public async Task Load_OldRecordWithoutIsFromImage_DefaultsToFalse()
    {
        Base imported = await ImportNewAsync(image);
        string json = await ReadRecordAsync(imported);
        string oldJson = json.Replace(",\r\n    \"isFromImage\": true", "", StringComparison.Ordinal)
            .Replace(",\n    \"isFromImage\": true", "", StringComparison.Ordinal);
        await File.WriteAllTextAsync(RecordPath(imported), oldJson, TestContext.Current.CancellationToken);

        Base loaded = Assert.Single(repository.Load().Bases);

        Assert.False(loaded.IsFromImage);
    }

    [Fact]
    public async Task DeleteAsync_BaseWithBuilds_DeletesItsBuilds()
    {
        Base imported = await ImportNewAsync(image);
        BuildRepository builds = new(DataFolder, image.ToArray().Length * 2, image.ToArray().Length);
        Build folderBuild;
        using (await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken))
            folderBuild = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(Directory.Exists(folderBuild.Folder));

        await repository.DeleteAsync(imported.Id, TestContext.Current.CancellationToken);

        Assert.False(Directory.Exists(folderBuild.Folder));
    }

    private async Task<string> ExtractToAsync(Base value, string name)
    {
        string extracted = Path.Combine(folder.FullPath, name);
        foreach ((string path, ManifestEntry entry) in value.Manifest.Entries)
        {
            string file = Path.Combine(extracted, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, await File.ReadAllBytesAsync(store.GetPath(entry.Hash), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        }

        return extracted;
    }

    private string BootPath(Base value) => Path.Combine(FolderPath(value), "files", "boot.HIP");

    private string BootObject(Base value) => store.GetPath(value.Manifest.Entries["files/boot.HIP"].Hash);

    private string LevelPath(Base value) => Path.Combine(FolderPath(value), "files", "b1", "b101.HIP");

    private string LevelObject(Base value) => store.GetPath(value.Manifest.Entries["files/b1/b101.HIP"].Hash);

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
    private sealed class InlineProgress(Action<FileProgress> report) : IProgress<FileProgress>
    {
        public void Report(FileProgress value) => report(value);
    }
}
