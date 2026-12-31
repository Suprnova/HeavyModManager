using HeavyModManager.Core.Storage;
using System.IO.Pipelines;
using System.Security.Cryptography;
using System.Text;

namespace HeavyModManager.Core.Tests.Storage;

public sealed class ObjectStoreTests : IDisposable
{
    private static readonly byte[] boot = [.. "boot"u8];

    private readonly TempFolder folder = new();
    private readonly ObjectStore store;

    public ObjectStoreTests() => store = new(folder.FullPath);

    public void Dispose() => folder.Dispose();

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(200_000)]
    public async Task AddAsync_NewContents_StoresThemUnderTheirHash(int size)
    {
        byte[] contents = RandomNumberGenerator.GetBytes(size);

        ManifestEntry entry = await AddAsync(contents);

        Assert.Equal(new(new(SHA256.HashData(contents)), size), entry);
        Assert.True(store.Contains(entry.Hash));
        Assert.Equal(contents, await ReadAsync(entry.Hash));
        Assert.Equal([store.GetPath(entry.Hash)], Files());
    }

    [Fact]
    public async Task AddAsync_SameContentsTwice_KeepsOneObject()
    {
        ManifestEntry first = await AddAsync(boot);
        ManifestEntry second = await AddAsync(boot);

        Assert.Equal(first, second);
        Assert.Equal([store.GetPath(first.Hash)], Files());
    }

    [Fact]
    public async Task AddAsync_SameContentsAtTheSameTime_KeepsOneObject()
    {
        for (int round = 0; round < 20; round++)
        {
            byte[] contents = RandomNumberGenerator.GetBytes(1000);

            ManifestEntry[] entries = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => AddAsync(contents))));

            ManifestEntry entry = Assert.Single(entries.Distinct());
            Assert.Equal(contents, await ReadAsync(entry.Hash));
            Assert.Equal(round + 1, Files().Length);
        }
    }

    [Fact]
    public async Task AddAsync_CancelledPartway_LeavesNothing()
    {
        Pipe pipe = new();
        await pipe.Writer.WriteAsync("partial"u8.ToArray(), TestContext.Current.CancellationToken);
        using CancellationTokenSource cancellation = new();

        Task<ManifestEntry> adding = store.AddAsync(pipe.Reader.AsStream(), cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adding);
        Assert.Empty(Files());
    }

    [Fact]
    public async Task AddAsync_SourceFailsPartway_LeavesNothing()
    {
        Pipe pipe = new();
        await pipe.Writer.WriteAsync("partial"u8.ToArray(), TestContext.Current.CancellationToken);

        Task<ManifestEntry> adding = store.AddAsync(pipe.Reader.AsStream(), TestContext.Current.CancellationToken);
        await pipe.Writer.CompleteAsync(new InvalidDataException());

        await Assert.ThrowsAsync<InvalidDataException>(() => adding);
        Assert.Empty(Files());
    }

    [Fact]
    public async Task AddAsync_NewContents_GivesTheObjectATimeFromItsHash()
    {
        ManifestEntry first = await AddAsync(boot);
        ManifestEntry second = await AddAsync([.. "bout"u8]);

        DateTime firstTime = File.GetLastWriteTimeUtc(store.GetPath(first.Hash));
        DateTime secondTime = File.GetLastWriteTimeUtc(store.GetPath(second.Hash));

        Assert.Equal(new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc), firstTime.Date);
        Assert.Equal(firstTime.Date, secondTime.Date);
        Assert.NotEqual(firstTime, secondTime);
    }

    [Fact]
    public async Task AddAsync_ObjectThatWasChanged_ReplacesIt()
    {
        ManifestEntry entry = await AddAsync(boot);
        await DamageAsync(store.GetPath(entry.Hash));

        await AddAsync(boot);

        Assert.Equal(boot, await ReadAsync(entry.Hash));
        await AssertEditsAreRefusedAsync(store.GetPath(entry.Hash));
    }

    [Fact]
    public async Task Object_EditedInPlace_RefusesTheEdit()
    {
        ManifestEntry entry = await AddAsync(boot);

        await AssertEditsAreRefusedAsync(store.GetPath(entry.Hash));

        Assert.Equal(boot, await ReadAsync(entry.Hash));
    }

    [Fact]
    public async Task Object_EditedThroughALink_RefusesTheEdit()
    {
        ManifestEntry entry = await AddAsync(boot);
        string link = Link(entry.Hash, "boot.HIP");

        await AssertEditsAreRefusedAsync(link);

        Assert.Equal(boot, await ReadAsync(entry.Hash));
    }

    [Fact]
    public async Task Object_LinkDeleted_StaysIntactAndProtected()
    {
        ManifestEntry entry = await AddAsync(boot);

        File.Delete(Link(entry.Hash, "boot.HIP"));

        Assert.Equal(boot, await ReadAsync(entry.Hash));
        await AssertEditsAreRefusedAsync(store.GetPath(entry.Hash));
    }

    [Fact]
    public void Contains_UnknownHash_ReturnsFalse() => Assert.False(store.Contains(new(SHA256.HashData(boot))));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sweep_ThroughALink_DeletesNothing(bool isWholeStoreLinked)
    {
        ManifestEntry entry = await AddAsync(boot);
        string stored = Path.GetRelativePath(folder.FullPath, store.GetPath(entry.Hash));
        string linked = isWholeStoreLinked ? "objects" : Path.GetDirectoryName(stored)!;
        string dataFolder = Path.Combine(folder.FullPath, "linked");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dataFolder, linked))!);
        await Links.CreateAsync(Path.Combine(dataFolder, linked), Path.Combine(folder.FullPath, linked));

        new ObjectStore(dataFolder).Sweep(new HashSet<ContentHash>());

        Assert.True(store.Contains(entry.Hash));
    }

    private Task<ManifestEntry> AddAsync(byte[] contents) =>
        store.AddAsync(new MemoryStream(contents), TestContext.Current.CancellationToken);

    private async Task<byte[]> ReadAsync(ContentHash hash)
    {
        await using FileStream stream = store.OpenRead(hash);
        using MemoryStream contents = new();
        await stream.CopyToAsync(contents, TestContext.Current.CancellationToken);
        return contents.ToArray();
    }

    // As a file system error, or a player who removed the protection first.
    private static async Task DamageAsync(string path)
    {
        File.Delete(path);
        await File.WriteAllTextAsync(path, "damaged", TestContext.Current.CancellationToken);
    }

    private string Link(ContentHash hash, string name)
    {
        string path = Path.Combine(folder.FullPath, name);
        new FileInfo(path).CreateAsHardLink(store.GetPath(hash));
        return path;
    }

    private string[] Files() => Directory.GetFiles(folder.FullPath, "*", SearchOption.AllDirectories);

    // Saving, appending, and pasting another file over it.
    private async Task AssertEditsAreRefusedAsync(string path)
    {
        string other = Path.Combine(folder.FullPath, "other");
        await File.WriteAllTextAsync(other, "edited", Encoding.UTF8, TestContext.Current.CancellationToken);

        Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(path, "edited"));
        Assert.Throws<UnauthorizedAccessException>(() => File.AppendAllText(path, "edited"));
        Assert.Throws<UnauthorizedAccessException>(() => File.Copy(other, path, overwrite: true));
    }
}
