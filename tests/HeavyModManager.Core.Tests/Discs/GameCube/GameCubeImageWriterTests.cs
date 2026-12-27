using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Discs.GameCube;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using System.Buffers.Binary;

namespace HeavyModManager.Core.Tests.Discs.GameCube;

public sealed class GameCubeImageWriterTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly ObjectStore store;
    private readonly BaseRepository repository;

    public GameCubeImageWriterTests()
    {
        store = new(DataFolder);
        repository = new(DataFolder, "readme", (_, disc) => $"{disc.Game}");
    }

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    private string OutputPath => Path.Combine(folder.FullPath, "out.iso");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task WriteAsync_ZeroGapImage_MatchesSourceByteForByteAndImportsToSameId()
    {
        GameCubeImage image = new(
            zeroDolPadding: true,
            ("boot.HIP", [1, 2, 3], 0),
            ("b1", null, 5),
            ("b101.HIP", [4, 5], 0),
            ("empty", null, 5),
            ("sb.ini", [], 0));
        byte[] sourceBytes = image.ToArray();
        Base imported = await ImportAsync(sourceBytes);

        await GameCubeImageWriter.WriteAsync(imported.Manifest, store, OutputPath, sourceBytes.Length, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(sourceBytes, await File.ReadAllBytesAsync(OutputPath, TestContext.Current.CancellationToken));
        ImportResult reimported = await repository.ImportAsync(OutputPath, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(imported.Id, Assert.IsType<AlreadyImported>(reimported).Base.Id);
    }

    [Fact]
    public async Task WriteAsync_IdenticalOverlappingRangesWithSameHash_Succeeds()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("a.bin", [1, 2, 3, 4], 0), ("b.bin", [1, 2, 3, 4], 0));
        uint aOffset = BinaryPrimitives.ReadUInt32BigEndian(image.ToArray().AsSpan(GameCubeImage.FileTableOffset + 12 + 4));
        image.Write(GameCubeImage.FileTableOffset + 24 + 4, aOffset);
        byte[] sourceBytes = image.ToArray();
        Base imported = await ImportAsync(sourceBytes);

        await GameCubeImageWriter.WriteAsync(imported.Manifest, store, OutputPath, sourceBytes.Length, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_FileEndsPastMinimumSize_ExtendsImageLength()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("boot.HIP", [1, 2, 3, 4, 5], 0));
        byte[] sourceBytes = image.ToArray();
        Base imported = await ImportAsync(sourceBytes);

        await GameCubeImageWriter.WriteAsync(imported.Manifest, store, OutputPath, minimumSize: 0x1000, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(sourceBytes.Length, new FileInfo(OutputPath).Length);
    }

    [Fact]
    public async Task WriteAsync_ReportsProgress()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("boot.HIP", new byte[1024], 0));
        Base imported = await ImportAsync(image.ToArray());
        List<FileProgress> reports = [];

        await GameCubeImageWriter.WriteAsync(
            imported.Manifest,
            store,
            OutputPath,
            image.ToArray().Length,
            new SynchronousProgress(reports.Add),
            TestContext.Current.CancellationToken);

        Assert.NotEmpty(reports);
        Assert.Equal(reports[^1].TotalBytes, reports[^1].CompletedBytes);
    }

    [Fact]
    public async Task WriteAsync_MissingSystemFile_ThrowsBeforeWriting()
    {
        Manifest manifest = await CreateValidManifestAsync();
        Manifest broken = new(manifest.Entries.Where(pair => !pair.Key.Equals("sys/bi2.bin", StringComparison.OrdinalIgnoreCase)));

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(broken, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_ExtraSystemFile_ThrowsBeforeWriting()
    {
        Manifest manifest = await CreateValidManifestAsync();
        ManifestEntry extra = await AddObjectAsync([1, 2, 3]);
        Manifest broken = new(manifest.Entries.Append(KeyValuePair.Create("sys/extra.bin", extra)));

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(broken, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_WrongFstSizeInHeader_ThrowsBeforeWriting()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("a.bin", [1, 2], 0));
        Base imported = await ImportAsync(image.ToArray());
        byte[] boot = await File.ReadAllBytesAsync(store.GetPath(imported.Manifest.Entries["sys/boot.bin"].Hash), TestContext.Current.CancellationToken);
        BinaryPrimitives.WriteUInt32BigEndian(boot.AsSpan(GameCubeHeader.BootFileTableSize), (uint)imported.Manifest.Entries["sys/fst.bin"].Size + 4);
        ManifestEntry badBoot = await AddObjectAsync(boot);
        Manifest broken = Replace(imported.Manifest, "sys/boot.bin", badBoot);

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(broken, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_ExtraFileInManifest_ThrowsBeforeWriting()
    {
        Manifest manifest = await CreateValidManifestAsync();
        ManifestEntry extra = await AddObjectAsync([9]);
        Manifest broken = new(manifest.Entries.Append(KeyValuePair.Create("files/extra.bin", extra)));

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(broken, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_FileListedInTableMissingFromManifest_ThrowsBeforeWriting()
    {
        Manifest manifest = await CreateValidManifestAsync();
        Manifest broken = new(manifest.Entries.Where(pair => !pair.Key.Equals("files/a.bin", StringComparison.OrdinalIgnoreCase)));

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(broken, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_FileSizeMismatch_ThrowsBeforeWriting()
    {
        Manifest manifest = await CreateValidManifestAsync();
        ManifestEntry wrongSize = await AddObjectAsync([1, 2, 3, 4, 5, 6]);
        Manifest broken = Replace(manifest, "files/a.bin", wrongSize);

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(broken, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_PartialOverlap_ThrowsBeforeWriting()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("a.bin", [1, 2, 3, 4], 0), ("b.bin", [5, 6, 7, 8], 0));
        uint aOffset = BinaryPrimitives.ReadUInt32BigEndian(image.ToArray().AsSpan(GameCubeImage.FileTableOffset + 12 + 4));
        image.Write(GameCubeImage.FileTableOffset + 24 + 4, aOffset + 2);
        Base imported = await ImportAsync(image.ToArray());

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(imported.Manifest, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    [Fact]
    public async Task WriteAsync_SameRangeDifferentHash_ThrowsBeforeWriting()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("a.bin", [1, 2, 3, 4], 0), ("b.bin", [5, 6, 7, 8], 0));
        uint aOffset = BinaryPrimitives.ReadUInt32BigEndian(image.ToArray().AsSpan(GameCubeImage.FileTableOffset + 12 + 4));
        Base imported = await ImportAsync(image.ToArray());
        byte[] fst = await File.ReadAllBytesAsync(store.GetPath(imported.Manifest.Entries["sys/fst.bin"].Hash), TestContext.Current.CancellationToken);
        BinaryPrimitives.WriteUInt32BigEndian(fst.AsSpan(24 + 4), aOffset);
        ManifestEntry badFst = await AddObjectAsync(fst);
        Manifest broken = Replace(imported.Manifest, "sys/fst.bin", badFst);

        await Assert.ThrowsAsync<InvalidDataException>(() => GameCubeImageWriter.WriteAsync(broken, store, OutputPath, 0x1000, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(File.Exists(OutputPath));
    }

    private async Task<Manifest> CreateValidManifestAsync()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("a.bin", [1, 2, 3], 0));
        return (await ImportAsync(image.ToArray())).Manifest;
    }

    private async Task<Base> ImportAsync(byte[] bytes)
    {
        string path = Path.Combine(folder.FullPath, $"{Guid.NewGuid():N}.iso");
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        return Assert.IsType<Imported>(await repository.ImportAsync(path, cancellationToken: TestContext.Current.CancellationToken)).Base;
    }

    private async Task<ManifestEntry> AddObjectAsync(byte[] bytes)
    {
        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        using MemoryStream stream = new(bytes);
        return await store.AddAsync(stream, TestContext.Current.CancellationToken);
    }

    private static Manifest Replace(Manifest manifest, string key, ManifestEntry replacement) =>
        new(manifest.Entries.Select(pair => pair.Key.Equals(key, StringComparison.OrdinalIgnoreCase) ? KeyValuePair.Create(pair.Key, replacement) : pair));

    private sealed class SynchronousProgress(Action<FileProgress> report) : IProgress<FileProgress>
    {
        public void Report(FileProgress value) => report(value);
    }
}
