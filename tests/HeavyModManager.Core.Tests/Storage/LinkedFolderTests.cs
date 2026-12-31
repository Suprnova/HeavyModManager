using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Tests.Storage;

public sealed class LinkedFolderTests : IDisposable
{
    private static readonly byte[] boot = [1, 2, 3];
    private static readonly byte[] level = [4, 5];

    private readonly TempFolder folder = new();
    private readonly ObjectStore store;
    private readonly LinkedFolder linked;

    public LinkedFolderTests()
    {
        store = new(folder.FullPath);
        linked = new(Root, store, new(folder.FullPath));
    }

    private string Root => Path.Combine(folder.FullPath, "linked");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task RepairAsync_NewFolder_ShowsEveryFileAsAProtectedLink()
    {
        Manifest manifest = await StoreAsync();

        await RepairAsync(manifest);

        Assert.Equal(["files/b1/b101.HIP", "files/boot.HIP", "sys/copy.bin"], Files());
        Assert.Equal(boot, await ReadAsync("files/boot.HIP"));
        Assert.Equal(level, await ReadAsync("files/b1/b101.HIP"));
        Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(FilePath("files/boot.HIP"), "edited"));

        // Writing to the object shows in the folder only if they're the same file.
        string stored = store.GetPath(manifest.Entries["files/boot.HIP"].Hash);
        DateTime time = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(stored, time);
        Assert.Equal(time, File.GetLastWriteTimeUtc(FilePath("files/boot.HIP")));
    }

    [Fact]
    public async Task RepairAsync_MissingAndChangedFiles_AreReplacedAndTheChangesKept()
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        File.Delete(FilePath("files/b1/b101.HIP"));
        await ReplaceAsync("files/boot.HIP", "mine");
        await File.WriteAllTextAsync(FilePath("files/notes.txt"), "added", TestContext.Current.CancellationToken);

        IReadOnlyList<string> recovered = await RepairAsync(manifest);

        Assert.Equal(level, await ReadAsync("files/b1/b101.HIP"));
        Assert.Equal(boot, await ReadAsync("files/boot.HIP"));
        Assert.True(File.Exists(FilePath("files/notes.txt")));
        Assert.Equal([Path.Combine(Recovered, "files", "boot.HIP")], recovered);
        Assert.Equal("mine", await File.ReadAllTextAsync(recovered[0], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RepairAsync_FileSwappedForAnotherOfTheSameSize_IsReplaced()
    {
        ManifestEntry ntsc = await store.AddAsync(new MemoryStream([1, 1, 1]), TestContext.Current.CancellationToken);
        ManifestEntry pal = await store.AddAsync(new MemoryStream([2, 2, 2]), TestContext.Current.CancellationToken);
        Manifest manifest = new([new("mn/mnu3.HOP", ntsc), new("mn-pal/mnu3.HOP", pal)]);
        await RepairAsync(manifest);
        File.Delete(FilePath("mn/mnu3.HOP"));
        File.Copy(FilePath("mn-pal/mnu3.HOP"), FilePath("mn/mnu3.HOP"));

        Assert.Single(await RepairAsync(manifest));

        Assert.Equal([1, 1, 1], await ReadAsync("mn/mnu3.HOP"));
    }

    [Fact]
    public async Task RepairAsync_CopyWithTheRightContents_BecomesALinkAgain()
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        File.Delete(FilePath("files/boot.HIP"));
        await File.WriteAllBytesAsync(FilePath("files/boot.HIP"), boot, TestContext.Current.CancellationToken);

        Assert.Empty(await RepairAsync(manifest));

        Assert.False(Directory.Exists(Recovered));
        Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(FilePath("files/boot.HIP"), "edited"));
    }

    [Fact]
    public async Task RepairAsync_FolderWhereAFileBelongs_IsMovedWithItsContents()
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        File.Delete(FilePath("files/boot.HIP"));
        Directory.CreateDirectory(FilePath("files/boot.HIP"));
        await File.WriteAllTextAsync(FilePath("files/boot.HIP/notes.txt"), "mine", TestContext.Current.CancellationToken);

        string moved = Assert.Single(await RepairAsync(manifest));

        Assert.True(File.Exists(Path.Combine(moved, "notes.txt")));
        Assert.Equal(boot, await ReadAsync("files/boot.HIP"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepairAsync_LinkWhereAFileBelongs_IsMovedWithoutFollowingIt(bool isTargetMissing)
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        string outside = CreateOutsideFolder();
        File.Delete(FilePath("files/boot.HIP"));
        await Links.CreateAsync(Path.GetFullPath(FilePath("files/boot.HIP")), outside);
        if (isTargetMissing)
            Directory.Delete(outside);

        string moved = Assert.Single(await RepairAsync(manifest));

        Assert.NotNull(new DirectoryInfo(moved).LinkTarget);
        Assert.Equal(!isTargetMissing, Directory.Exists(outside));
        Assert.Equal(boot, await ReadAsync("files/boot.HIP"));
    }

    [Fact]
    public async Task RepairAsync_MoreLinksThanNtfsAllows_CopiesTheRest()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only NTFS has a limit this low.");
        ManifestEntry entry = await store.AddAsync(new MemoryStream(boot), TestContext.Current.CancellationToken);
        Manifest manifest = new(Enumerable.Range(0, 1030).Select(i => KeyValuePair.Create($"files/{i}.HIP", entry)));

        await RepairAsync(manifest);

        Assert.Equal(1030, Files().Length);
        foreach (string file in Files())
        {
            Assert.Equal(boot, await ReadAsync(file));
            Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(FilePath(file), "edited"));
        }

        Assert.True(await linked.DeleteAsync(manifest));
    }

    [Fact]
    public async Task RepairAsync_ThroughALink_WritesNothingOutside()
    {
        Manifest manifest = await StoreAsync();
        string outside = CreateOutsideFolder();
        Directory.CreateDirectory(Root);
        await Links.CreateAsync(FilePath("files"), outside);

        await Assert.ThrowsAsync<IOException>(() => RepairAsync(manifest));

        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsync_UntouchedFolder_RemovesItAndKeepsTheObjects(bool isManifestKnown)
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);

        Assert.True(await linked.DeleteAsync(isManifestKnown ? manifest : null));

        Assert.False(Directory.Exists(Root));
        Assert.All(manifest.Entries.Values, entry => Assert.True(store.Contains(entry.Hash)));
    }

    [Theory]
    [InlineData(true, -14 * 3600)]
    [InlineData(true, 3)]
    [InlineData(true, 14 * 3600)]
    [InlineData(true, 366 * 24 * 3600)]
    [InlineData(false, -14 * 3600)]
    [InlineData(false, 3)]
    [InlineData(false, 14 * 3600)]
    public async Task DeleteAsync_FilesWithShiftedTimes_StillRemovesThem(bool isManifestKnown, int seconds)
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        foreach (string file in manifest.Entries.Values.Select(entry => store.GetPath(entry.Hash)).Distinct())
            File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file).AddSeconds(seconds));

        Assert.True(await linked.DeleteAsync(isManifestKnown ? manifest : null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsync_FolderWithThePlayersFiles_KeepsOnlyThose(bool isManifestKnown)
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        await ReplaceAsync("files/boot.HIP", "changed");
        await File.WriteAllTextAsync(FilePath("files/b1/notes.txt"), "added", TestContext.Current.CancellationToken);

        Assert.False(await linked.DeleteAsync(isManifestKnown ? manifest : null));

        Assert.Equal(["files/b1/notes.txt", "files/boot.HIP"], Files());
        Assert.False(Directory.Exists(FilePath("sys")));
    }

    [Fact]
    public async Task DeleteAsync_UneditedCopyThePlayerMade_KeepsIt()
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        File.Copy(FilePath("files/boot.HIP"), FilePath("files/boot - Copy.HIP"));

        Assert.False(await linked.DeleteAsync(manifest));

        Assert.Equal(["files/boot - Copy.HIP"], Files());
    }

    [Theory]
    [InlineData("files")]
    [InlineData("")]
    public async Task DeleteAsync_ThroughALink_DeletesNothingOutside(string link)
    {
        Manifest manifest = await StoreAsync();
        await RepairAsync(manifest);
        string outside = CreateOutsideFolder();
        Directory.Delete(outside);
        Directory.Move(FilePath(link), outside);
        await Links.CreateAsync(FilePath(link), outside);
        string[] before = Directory.GetFiles(outside, "*", SearchOption.AllDirectories);

        Assert.False(await linked.DeleteAsync(manifest));

        Assert.NotEmpty(before);
        Assert.Equal(before, Directory.GetFiles(outside, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task DeleteAsync_NoFolder_ReturnsTrue() => Assert.True(await linked.DeleteAsync(null));

    private async Task<Manifest> StoreAsync()
    {
        ManifestEntry bootEntry = await store.AddAsync(new MemoryStream(boot), TestContext.Current.CancellationToken);
        ManifestEntry levelEntry = await store.AddAsync(new MemoryStream(level), TestContext.Current.CancellationToken);
        return new(
        [
            new("files/boot.HIP", bootEntry),
            new("files/b1/b101.HIP", levelEntry),
            new("sys/copy.bin", bootEntry),
        ]);
    }

    private string Recovered => Path.Combine(folder.FullPath, "recovered");

    private Task<IReadOnlyList<string>> RepairAsync(Manifest manifest) =>
        linked.RepairAsync(manifest, new(Recovered), cancellationToken: TestContext.Current.CancellationToken);

    private string FilePath(string name) => Path.TrimEndingDirectorySeparator(Path.Combine(Root, name));

    private Task<byte[]> ReadAsync(string name) => File.ReadAllBytesAsync(FilePath(name), TestContext.Current.CancellationToken);

    // As an editor that saves a new file in place of the old one.
    private async Task ReplaceAsync(string name, string contents)
    {
        File.Delete(FilePath(name));
        await File.WriteAllTextAsync(FilePath(name), contents, TestContext.Current.CancellationToken);
    }

    private string CreateOutsideFolder() => Directory.CreateDirectory(Path.Combine(folder.FullPath, "outside")).FullName;

    private string[] Files() =>
    [
        .. Directory.GetFiles(Root, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(Root, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal),
    ];
}
