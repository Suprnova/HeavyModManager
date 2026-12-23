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
    public async Task Create_NewFolder_ShowsEveryFileAsAProtectedLink()
    {
        Manifest manifest = await StoreAsync();

        linked.Create(manifest);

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
    public async Task Create_ExistingFolder_AddsOnlyWhatIsMissing()
    {
        Manifest manifest = await StoreAsync();
        linked.Create(manifest);
        File.Delete(FilePath("files/b1/b101.HIP"));
        await ReplaceAsync("files/boot.HIP", "mine");

        linked.Create(manifest);

        Assert.Equal(level, await ReadAsync("files/b1/b101.HIP"));
        Assert.Equal("mine"u8.ToArray(), await ReadAsync("files/boot.HIP"));
    }

    [Fact]
    public async Task Create_MoreLinksThanNtfsAllows_CopiesTheRest()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only NTFS has a limit this low.");
        ManifestEntry entry = await store.AddAsync(new MemoryStream(boot), TestContext.Current.CancellationToken);
        Manifest manifest = new(Enumerable.Range(0, 1030).Select(i => KeyValuePair.Create($"files/{i}.HIP", entry)));

        linked.Create(manifest);

        Assert.Equal(1030, Files().Length);
        foreach (string file in Files())
        {
            Assert.Equal(boot, await ReadAsync(file));
            Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(FilePath(file), "edited"));
        }

        Assert.True(linked.Delete(manifest));
    }

    [Fact]
    public async Task Create_ThroughALink_WritesNothingOutside()
    {
        Manifest manifest = await StoreAsync();
        string outside = CreateOutsideFolder();
        Directory.CreateDirectory(Root);
        await Links.CreateAsync(FilePath("files"), outside);

        Assert.Throws<IOException>(() => linked.Create(manifest));

        Assert.Empty(Directory.GetFileSystemEntries(outside));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_UntouchedFolder_RemovesItAndKeepsTheObjects(bool isManifestKnown)
    {
        Manifest manifest = await StoreAsync();
        linked.Create(manifest);

        Assert.True(linked.Delete(isManifestKnown ? manifest : null));

        Assert.False(Directory.Exists(Root));
        Assert.All(manifest.Entries.Values, entry => Assert.True(store.Contains(entry.Hash)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_FolderWithThePlayersFiles_KeepsOnlyThose(bool isManifestKnown)
    {
        Manifest manifest = await StoreAsync();
        linked.Create(manifest);
        await ReplaceAsync("files/boot.HIP", "changed");
        await File.WriteAllTextAsync(FilePath("files/b1/notes.txt"), "added", TestContext.Current.CancellationToken);

        Assert.False(linked.Delete(isManifestKnown ? manifest : null));

        Assert.Equal(["files/b1/notes.txt", "files/boot.HIP"], Files());
        Assert.False(Directory.Exists(FilePath("sys")));
    }

    [Fact]
    public async Task Delete_UneditedCopyThePlayerMade_KeepsIt()
    {
        Manifest manifest = await StoreAsync();
        linked.Create(manifest);
        File.Copy(FilePath("files/boot.HIP"), FilePath("files/boot - Copy.HIP"));

        Assert.False(linked.Delete(manifest));

        Assert.Equal(["files/boot - Copy.HIP"], Files());
    }

    [Theory]
    [InlineData("files")]
    [InlineData("")]
    public async Task Delete_ThroughALink_DeletesNothingOutside(string link)
    {
        Manifest manifest = await StoreAsync();
        linked.Create(manifest);
        string outside = CreateOutsideFolder();
        Directory.Delete(outside);
        Directory.Move(FilePath(link), outside);
        await Links.CreateAsync(FilePath(link), outside);
        string[] before = Directory.GetFiles(outside, "*", SearchOption.AllDirectories);

        Assert.False(linked.Delete(manifest));

        Assert.NotEmpty(before);
        Assert.Equal(before, Directory.GetFiles(outside, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Delete_NoFolder_ReturnsTrue() => Assert.True(linked.Delete(null));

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
