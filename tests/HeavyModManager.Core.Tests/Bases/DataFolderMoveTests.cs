using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests.Discs.GameCube;
using System.Diagnostics;

namespace HeavyModManager.Core.Tests.Bases;

public sealed class DataFolderMoveTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly BaseRepository repository;
    private long freeSpace = long.MaxValue;

    public DataFolderMoveTests() => repository = Open(Source);

    private string Source => Path.Combine(folder.FullPath, "old", "data");

    private string Destination => Path.Combine(folder.FullPath, "new", "HeavyModManager");

    public void Dispose() => folder.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_Bases_AreCompleteInTheNewFolderAndGoneFromTheOld(bool allowLinks)
    {
        Base imported = await ImportAsync();
        bool isSwitched = false;

        MoveResult result = await MoveAsync(allowLinks, () =>
        {
            isSwitched = true;
            Assert.True(repository.IsComplete(imported));
        });

        Assert.Equal(new Moved(HasLeftovers: false), result);
        Assert.True(isSwitched);
        Assert.False(Directory.Exists(Source));
        BaseRepository moved = Open(Destination);
        Assert.Equal(imported.Id, Assert.Single(moved.Load().Bases).Id);
        Checked found = Assert.IsType<Checked>(await moved.VerifyAsync(imported.Id, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Empty(found.LostFiles);
        Assert.Empty(found.RecoveredFiles);
        Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(BootPath(Destination, imported), "edited"));
        Assert.True(File.Exists(Path.Combine(Destination, "README.txt")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_ThePlayersFiles_AreKept(bool allowLinks)
    {
        Base imported = await ImportAsync();
        await WriteAsync(Path.Combine(Source, "bases", imported.Id, "files", "notes.txt"), "added");
        await WriteAsync(Path.Combine(Source, "bases", "mine", "a.txt"), "own folder");
        await WriteAsync(Path.Combine(Source, "recovered", "b.txt"), "recovered");
        await WriteAsync(Path.Combine(Source, "settings.json"), "settings");
        File.Delete(BootPath(Source, imported));
        await WriteAsync(BootPath(Source, imported), "changed");

        Assert.Equal(new Moved(HasLeftovers: false), await MoveAsync(allowLinks));

        Assert.Equal("added", await ReadAsync(Path.Combine(Destination, "bases", imported.Id, "files", "notes.txt")));
        Assert.Equal("own folder", await ReadAsync(Path.Combine(Destination, "bases", "mine", "a.txt")));
        Assert.Equal("recovered", await ReadAsync(Path.Combine(Destination, "recovered", "b.txt")));
        Assert.Equal("changed", await ReadAsync(Path.Combine(Destination, "recovered", imported.Id, "files", "boot.HIP")));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(BootPath(Destination, imported), TestContext.Current.CancellationToken));
        Assert.Equal([Path.Combine(Source, "settings.json")], Directory.GetFileSystemEntries(Source));
    }

    [Fact]
    public async Task MoveAsync_FileOnlyInTheFolder_IsNotLost()
    {
        Base imported = await ImportAsync();
        File.Delete(new ObjectStore(Source).GetPath(imported.Manifest.Entries["files/boot.HIP"].Hash));

        await MoveAsync(allowLinks: false);

        Assert.True(Open(Destination).IsComplete(imported));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_LostRecord_KeepsTheBaseUnreadable(bool allowLinks)
    {
        Base imported = await ImportAsync();
        File.Delete(Path.Combine(Source, "manifests", "bases", $"{imported.Id}.json"));

        Assert.Equal(new Moved(HasLeftovers: false), await MoveAsync(allowLinks));

        Assert.Equal(new UnreadableBase(imported.Id, UnreadableBaseReason.Missing), Assert.Single(Open(Destination).Load().Unreadable));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(BootPath(Destination, imported), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_RecordNamedLikeTheParentFolder_DoesNotReplaceTheSettings(bool allowLinks)
    {
        Base imported = await ImportAsync();
        string records = Path.Combine(Source, "manifests", "bases");
        string record = await ReadAsync(Path.Combine(records, $"{imported.Id}.json"));
        await WriteAsync(
            Path.Combine(records, "...json"),
            record.Replace(imported.Id, "..", StringComparison.Ordinal).Replace("files/boot.HIP", "settings.json", StringComparison.Ordinal));
        string settings = Path.Combine(Destination, "settings.json");

        await MoveAsync(allowLinks, () => File.WriteAllText(settings, "settings"));

        Assert.Equal("settings", await ReadAsync(settings));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_SwitchFails_LeavesEverythingInTheOldFolder(bool allowLinks)
    {
        Base imported = await ImportAsync();
        string[] files = ListFiles(Source);

        await Assert.ThrowsAsync<IOException>(() => MoveAsync(allowLinks, () => throw new IOException("settings")));

        Assert.Equal(files, ListFiles(Source));
        Assert.True(repository.IsComplete(imported));
        Assert.False(Directory.Exists(Destination));
    }

    [Fact]
    public async Task MoveAsync_Cancelled_LeavesEverythingInTheOldFolder()
    {
        await ImportAsync();
        string[] files = ListFiles(Source);
        using CancellationTokenSource cancellation = new();
        bool isSwitched = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.MoveAsync(
            Destination, () => isSwitched = true, allowLinks: false, new CancelWhenHalfDone(cancellation), cancellation.Token));

        Assert.False(isSwitched);
        Assert.Equal(files, ListFiles(Source));
        Assert.False(Directory.Exists(Destination));
    }

    [Fact]
    public async Task MoveAsync_NotEnoughSpace_SaysHowMuchIsMissing()
    {
        await ImportAsync();
        freeSpace = 0;

        MoveNeedsSpace result = Assert.IsType<MoveNeedsSpace>(await MoveAsync(allowLinks: false));

        Assert.True(result.MissingBytes > 0);
        Assert.False(Directory.Exists(Destination));
        Assert.Single(repository.Load().Bases);
        Assert.IsType<Moved>(await MoveAsync(allowLinks: true));
    }

    [Fact]
    public async Task MoveAsync_AfterACrash_ContinuesInTheSameFolder()
    {
        Base imported = await ImportAsync();
        await new ObjectStore(Destination).AddAsync(new MemoryStream([1, 2, 3]), TestContext.Current.CancellationToken);
        await WriteAsync(Path.Combine(Destination, "tmp", "left.hmm-staged"), "partial");

        Assert.Null(repository.CheckMove(Destination));
        await MoveAsync(allowLinks: false);

        Assert.True(Open(Destination).IsComplete(imported));
        Assert.Empty(Directory.GetFiles(Path.Combine(Destination, "tmp")));
    }

    [Fact]
    public async Task CheckMove_UnsuitableFolders_SaysWhy()
    {
        await ImportAsync();
        await Open(Destination).ImportAsync(Path.Combine(folder.FullPath, "game.iso"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(MoveProblem.SameFolder, repository.CheckMove(Source));
        Assert.Equal(MoveProblem.InsideItself, repository.CheckMove(Path.Combine(Source, "bases", "new")));
        Assert.Equal(MoveProblem.HasGames, repository.CheckMove(Destination));
        Task<MoveResult> move = MoveAsync(allowLinks: true);
        await Assert.ThrowsAsync<ArgumentException>(() => move);
    }

    [Theory]
    [InlineData("saves", null)]
    [InlineData("objects", null)]
    [InlineData(null, "saves")]
    [InlineData(null, "saves/mine")]
    [InlineData("saves", "saves")]
    public async Task MoveAsync_ThroughALink_IsRefusedAndChangesNothing(string? sourceLink, string? destinationLink)
    {
        Base imported = await ImportAsync();
        string outside = Path.GetFullPath(Path.Combine(folder.FullPath, "outside"));
        await WriteAsync(Path.Combine(outside, "save.gci"), "save data");
        if (sourceLink is "objects")
            Directory.Move(Path.Combine(Source, "objects"), Path.Combine(outside, "objects"));
        if (sourceLink is not null)
            await LinkAsync(Path.Combine(Source, sourceLink), sourceLink is "objects" ? Path.Combine(outside, "objects") : outside);
        if (destinationLink is not null)
            await LinkAsync(Path.Combine(Destination, destinationLink), outside);
        string[] files = ListFiles(folder.FullPath);

        Assert.Equal(MoveProblem.HasLinks, repository.CheckMove(Destination));
        await Assert.ThrowsAsync<ArgumentException>(() => MoveAsync(allowLinks: true));

        Assert.Equal(files, ListFiles(folder.FullPath));
        Assert.Equal("save data", await ReadAsync(Path.Combine(outside, "save.gci")));
        Assert.True(repository.IsComplete(imported));
    }

    [Theory]
    [InlineData("saves", true)]
    [InlineData("saves", false)]
    [InlineData("recovered", true)]
    [InlineData("recovered", false)]
    public async Task MoveAsync_DifferentFileInTheNewFolder_IsRefusedAndKeepsBoth(string parent, bool allowLinks)
    {
        await ImportAsync();
        await WriteAsync(Path.Combine(Source, parent, "mine", "save.gci"), "old save");
        await WriteAsync(Path.Combine(Destination, parent, "mine", "save.gci"), "new save");

        Exception? exception = await Record.ExceptionAsync(() => MoveAsync(allowLinks));

        Assert.Equal("new save", await ReadAsync(Path.Combine(Destination, parent, "mine", "save.gci")));
        Assert.Equal("old save", await ReadAsync(Path.Combine(Source, parent, "mine", "save.gci")));
        Assert.IsType<ArgumentException>(exception);
        Assert.Equal(MoveProblem.HasOtherFiles, repository.CheckMove(Destination));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_FileRecoveredDuringTheMove_DoesNotReplaceAnother(bool allowLinks)
    {
        Base imported = await ImportAsync();
        File.Delete(BootPath(Source, imported));
        await WriteAsync(BootPath(Source, imported), "changed");
        string other = Path.Combine(Destination, "recovered", imported.Id, "files", "boot.HIP");
        await WriteAsync(other, "other");

        Exception? exception = await Record.ExceptionAsync(() => MoveAsync(allowLinks));

        Assert.Equal("other", await ReadAsync(other));
        Assert.IsType<IOException>(exception);
        Assert.True(repository.IsComplete(imported));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_SaveMovedBeforeACrash_IsReplaced(bool allowLinks)
    {
        await ImportAsync();
        string save = Path.Combine(Source, "saves", "mine", "save.gci");
        string copied = Path.Combine(Destination, "saves", "mine", "save.gci");
        await WriteAsync(save, "save data");
        Directory.CreateDirectory(Path.GetDirectoryName(copied)!);
        File.Copy(save, copied);

        Assert.Equal(new Moved(HasLeftovers: false), await MoveAsync(allowLinks));

        Assert.Equal("save data", await ReadAsync(copied));
    }

    [Fact]
    public async Task MoveAsync_LinkInsideAFolder_StaysBehind()
    {
        await ImportAsync();
        string outside = Path.GetFullPath(Path.Combine(folder.FullPath, "outside"));
        await WriteAsync(Path.Combine(outside, "save.gci"), "save data");
        await LinkAsync(Path.Combine(Source, "saves", "mine"), outside);

        Assert.Equal(new Moved(HasLeftovers: true), await MoveAsync(allowLinks: true));

        Assert.Equal("save data", await ReadAsync(Path.Combine(outside, "save.gci")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "saves", "mine")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_Saves_AreKept(bool allowLinks)
    {
        Base imported = await ImportAsync();
        await WriteAsync(Path.Combine(Source, "saves", imported.Id, "dolphin", "save.gci"), "save data");

        Assert.Equal(new Moved(HasLeftovers: false), await MoveAsync(allowLinks));

        Assert.Equal("save data", await ReadAsync(Path.Combine(Destination, "saves", imported.Id, "dolphin", "save.gci")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoveAsync_Builds_AreDroppedButNotThePlayersFiles(bool allowLinks)
    {
        Base imported = await ImportAsync();
        BuildRepository builds = new(Source);
        Build build;
        using (await DataFolderLock.AcquireAsync(Source, TestContext.Current.CancellationToken))
            build = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);

        await WriteAsync(Path.Combine(build.Folder, "notes.txt"), "added");

        Assert.Equal(new Moved(HasLeftovers: false), await MoveAsync(allowLinks));

        Assert.Equal("added", await ReadAsync(Path.Combine(Destination, "recovered", "builds", $"{build.Key}", "notes.txt")));
        Assert.False(Directory.Exists(Path.Combine(Destination, "builds")));
        Assert.False(Directory.Exists(build.Folder));
    }

    [Fact]
    public async Task MoveAsync_BuildInUse_ThrowsIOExceptionBeforeDoingAnything()
    {
        Base imported = await ImportAsync();
        BuildRepository builds = new(Source);
        Build build;
        using (await DataFolderLock.AcquireAsync(Source, TestContext.Current.CancellationToken))
            build = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);

        using Process emulator = build.Start(OperatingSystem.IsWindows() ? new("ping", ["-n", "30", "127.0.0.1"]) { RedirectStandardOutput = true } : new("sleep", ["30"]));
        try
        {
            await Assert.ThrowsAsync<IOException>(() => MoveAsync(allowLinks: false));
        }
        finally
        {
            emulator.Kill();
            await emulator.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        Assert.False(Directory.Exists(Destination));
        Assert.True(Directory.Exists(build.Folder));
    }

    private BaseRepository Open(string dataFolder) => new(dataFolder, "about this folder", (title, disc) => title ?? $"{disc.Game}", _ => freeSpace);

    private async Task<Base> ImportAsync()
    {
        string disc = Path.Combine(folder.FullPath, "game.iso");
        await File.WriteAllBytesAsync(disc, new GameCubeImage(("boot.HIP", [1, 2, 3], 0), ("b1", null, 4), ("b101.HIP", [4, 5], 0)).ToArray(), TestContext.Current.CancellationToken);
        return Assert.IsType<Imported>(await repository.ImportAsync(disc, cancellationToken: TestContext.Current.CancellationToken)).Base;
    }

    private Task<MoveResult> MoveAsync(bool allowLinks, Action? switchTo = null) =>
        repository.MoveAsync(Destination, switchTo ?? (() => { }), allowLinks, progress: null, TestContext.Current.CancellationToken);

    private static Task LinkAsync(string path, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return Links.CreateAsync(Path.GetFullPath(path), target);
    }

    private static string BootPath(string dataFolder, Base value) => Path.Combine(dataFolder, "bases", value.Id, "files", "boot.HIP");

    private static string[] ListFiles(string path) => [.. Directory.GetFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    private static Task<string> ReadAsync(string path) => File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

    private static async Task WriteAsync(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, contents, TestContext.Current.CancellationToken);
    }

    private sealed class CancelWhenHalfDone(CancellationTokenSource cancellation) : IProgress<FileProgress>
    {
        public void Report(FileProgress value)
        {
            if (value.CompletedBytes * 2 > value.TotalBytes)
                cancellation.Cancel();
        }
    }
}
