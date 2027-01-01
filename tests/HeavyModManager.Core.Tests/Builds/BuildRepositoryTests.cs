using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests.Discs.GameCube;
using System.Diagnostics;
using System.Globalization;

namespace HeavyModManager.Core.Tests.Builds;

public sealed class BuildRepositoryTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly BaseRepository baseRepository;

    public BuildRepositoryTests() => baseRepository = new(DataFolder, "readme", (_, disc) => $"{disc.Game}");

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    private string BuildsFolder => Path.Combine(DataFolder, "builds");

    private string LocksFolder => Path.Combine(DataFolder, "locks");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task GetOrCreateAsync_FolderBuild_ReusesAndRepairsDamage()
    {
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("boot.HIP", [1, 2, 3], 0)));
        BuildRepository builds = new(DataFolder);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        Build first = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(Path.Combine(first.Folder, "sys", "main.dol"), first.LaunchPath);
        Assert.True(File.Exists(first.LaunchPath));

        string filePath = Path.Combine(first.Folder, "files", "boot.HIP");
        File.Delete(filePath);
        await File.WriteAllBytesAsync(filePath, [9, 9, 9], TestContext.Current.CancellationToken);

        Build repaired = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(first.Key, repaired.Key);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(filePath, TestContext.Current.CancellationToken));
        Assert.Equal([9, 9, 9], await File.ReadAllBytesAsync(Path.Combine(DataFolder, "recovered", "builds", first.Key.ToString(), "files", "boot.HIP"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetOrCreateAsync_FolderBuild_MarksOnlyTheEndOfTheTitle()
    {
        Base imported = await ImportAsync(new(zeroDolPadding: true, ("boot.HIP", [1, 2, 3], 0)));
        byte[] original = await File.ReadAllBytesAsync(new ObjectStore(DataFolder).GetPath(imported.Manifest.Entries["sys/boot.bin"].Hash), TestContext.Current.CancellationToken);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        Build build = await new BuildRepository(DataFolder).GetOrCreateAsync(imported.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);

        byte[] header = await File.ReadAllBytesAsync(Path.Combine(build.Folder, "sys", "boot.bin"), TestContext.Current.CancellationToken);
        Assert.Equal("HeavyModManager"u8, header.AsSpan(0x3E0, 15));
        Assert.Equal(original[..0x3E0], header[..0x3E0]);
        Assert.Equal(original[0x400..], header[0x400..]);
    }

    [Fact]
    public async Task GetOrCreateAsync_ImageBuild_ReusesIntactAndRewritesChanged()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("boot.HIP", [1, 2, 3], 0));
        int imageLength = image.ToArray().Length;
        Base imported = await ImportAsync(image);
        BuildRepository builds = new(DataFolder, imageLength * 2, imageLength);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        Build first = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);
        DateTime originalTime = File.GetLastWriteTimeUtc(first.LaunchPath);

        Build reused = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(originalTime, File.GetLastWriteTimeUtc(reused.LaunchPath));

        File.SetLastWriteTimeUtc(first.LaunchPath, originalTime.AddMinutes(5));
        Build rewritten = await builds.GetOrCreateAsync(imported.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(originalTime, File.GetLastWriteTimeUtc(rewritten.LaunchPath));
        Assert.Equal(image.ToArray(), await File.ReadAllBytesAsync(rewritten.LaunchPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetOrCreateAsync_ImageBudget_EvictsOldestUnlockedFirst()
    {
        GameCubeImage image1 = new(zeroDolPadding: true, ("a.bin", [1], 0));
        GameCubeImage image2 = new(zeroDolPadding: true, ("a.bin", [2], 0));
        GameCubeImage image3 = new(zeroDolPadding: true, ("a.bin", [3], 0));
        int size = image1.ToArray().Length;

        Base b1 = await ImportAsync(image1);
        Base b2 = await ImportAsync(image2);
        Base b3 = await ImportAsync(image3);
        BuildRepository builds = new(DataFolder, size * 2, size);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        Build build1 = await builds.GetOrCreateAsync(b1.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);
        Build build2 = await builds.GetOrCreateAsync(b2.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);

        await WriteLockAsync(build1, "");
        await WriteLockAsync(build2, "");
        File.SetLastWriteTimeUtc(LockPath(build1), DateTime.UtcNow.AddMinutes(-1));
        File.SetLastWriteTimeUtc(LockPath(build2), DateTime.UtcNow.AddMinutes(-10));

        await builds.GetOrCreateAsync(b3.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(File.Exists(build1.LaunchPath));
        Assert.False(File.Exists(build2.LaunchPath));
    }

    [Fact]
    public async Task GetOrCreateAsync_ImageBudget_KeepsInUseAndWritesAnyway()
    {
        GameCubeImage image1 = new(zeroDolPadding: true, ("a.bin", [1], 0));
        GameCubeImage image2 = new(zeroDolPadding: true, ("a.bin", [2], 0));
        int size = image1.ToArray().Length;

        Base b1 = await ImportAsync(image1);
        Base b2 = await ImportAsync(image2);
        BuildRepository builds = new(DataFolder, size, size);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        Build build1 = await builds.GetOrCreateAsync(b1.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);
        await WriteLockAsync(build1, DescribeThisProcess(TimeSpan.Zero));

        Build build2 = await builds.GetOrCreateAsync(b2.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(File.Exists(build1.LaunchPath));
        Assert.True(File.Exists(build2.LaunchPath));
    }

    [Fact]
    public async Task GetOrCreateAsync_ImageBudgetInALinkedFolder_EvictsNothing()
    {
        GameCubeImage image1 = new(zeroDolPadding: true, ("a.bin", [1], 0));
        GameCubeImage image2 = new(zeroDolPadding: true, ("a.bin", [2], 0));
        int size = image1.ToArray().Length;

        Base b1 = await ImportAsync(image1);
        Base b2 = await ImportAsync(image2);
        BuildRepository builds = new(DataFolder, size, size);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        Build build1 = await builds.GetOrCreateAsync(b1.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);
        await LinkBuildsFolderAsync();

        Build build2 = await builds.GetOrCreateAsync(b2.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(File.Exists(build1.LaunchPath));
        Assert.True(File.Exists(build2.LaunchPath));
    }

    [Fact]
    public async Task GetOrCreateAsync_ImageBuildInALinkedFolder_ChangesNothingOutside()
    {
        GameCubeImage image = new(zeroDolPadding: true, ("a.bin", [1], 0));
        Base imported = await ImportAsync(image);
        BuildRepository builds = new(DataFolder, long.MaxValue, image.ToArray().Length);
        string outside = Directory.CreateDirectory(Path.Combine(folder.FullPath, "outside")).FullName;
        string outsideImage = Path.Combine(outside, "game.iso");
        await File.WriteAllTextAsync(outsideImage, "mine", TestContext.Current.CancellationToken);
        Directory.CreateDirectory(BuildsFolder);
        await Links.CreateAsync(Path.Combine(BuildsFolder, BuildRepository.GetKey(imported.Manifest, BuildKind.OriginalImage).ToString()), outside);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => builds.GetOrCreateAsync(imported.Manifest, BuildKind.OriginalImage, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("mine", await File.ReadAllTextAsync(outsideImage, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteUnneededAsync_BuildsWithPlayerFiles_RecoversPlayerFilesAndIgnoresUnknownFolders()
    {
        Base kept = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [1], 0)));
        Base dropped = await ImportAsync(new(zeroDolPadding: true, ("a.bin", [2], 0)));
        BuildRepository builds = new(DataFolder);

        string unknownFolder = Path.Combine(BuildsFolder, "my-custom-folder");
        Directory.CreateDirectory(unknownFolder);
        await File.WriteAllTextAsync(Path.Combine(unknownFolder, "note.txt"), "keep", TestContext.Current.CancellationToken);

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        Build keptBuild = await builds.GetOrCreateAsync(kept.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);
        Build droppedBuild = await builds.GetOrCreateAsync(dropped.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);
        await WriteLockAsync(droppedBuild, "");

        await File.WriteAllTextAsync(Path.Combine(droppedBuild.Folder, "player.txt"), "mine", TestContext.Current.CancellationToken);

        await builds.DeleteUnneededAsync([kept.Manifest]);

        Assert.True(Directory.Exists(keptBuild.Folder));
        Assert.False(Directory.Exists(droppedBuild.Folder));
        Assert.False(File.Exists(LockPath(droppedBuild)));
        Assert.Equal("mine", await File.ReadAllTextAsync(Path.Combine(DataFolder, "recovered", "builds", droppedBuild.Key.ToString(), "player.txt"), TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(unknownFolder, "note.txt")));
    }

    [Fact]
    public async Task DeleteUnneededAsync_ThroughALink_DeletesNothing()
    {
        Build build = await CreateBuildAsync();
        await LinkBuildsFolderAsync();

        await new BuildRepository(DataFolder).DeleteUnneededAsync([]);

        Assert.True(File.Exists(build.LaunchPath));
    }

    [Fact]
    public async Task Start_LockFileIsALink_ChangesNothingOutside()
    {
        Build build = await CreateBuildAsync();
        string outside = Path.Combine(folder.FullPath, "outside.txt");
        await File.WriteAllTextAsync(outside, "mine", TestContext.Current.CancellationToken);
        new FileInfo(LockPath(build)).CreateAsHardLink(outside);

        using Process process = build.Start(new("dotnet", "--version") { RedirectStandardOutput = true });
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal("mine", await File.ReadAllTextAsync(outside, TestContext.Current.CancellationToken));
        Assert.StartsWith($"{process.Id} ", await File.ReadAllTextAsync(LockPath(build), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IsInUse_RunningProcess_IsNoticedByOtherRepositories()
    {
        Build build = await CreateBuildAsync();

        await WriteLockAsync(build, DescribeThisProcess(TimeSpan.Zero));

        Assert.True(build.IsInUse);
        Assert.True(new BuildRepository(DataFolder).IsAnyInUse());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a process")]
    [InlineData("0 2026-01-01T00:00:00.0000000Z")]
    [InlineData("2147483647 2026-01-01T00:00:00.0000000Z")]
    public async Task IsInUse_LockWithoutARunningProcess_IsFalse(string contents)
    {
        Build build = await CreateBuildAsync();

        await WriteLockAsync(build, contents);

        Assert.False(build.IsInUse);
    }

    [Fact]
    public async Task IsInUse_ProcessIdUsedAgain_IsFalse()
    {
        Build build = await CreateBuildAsync();

        await WriteLockAsync(build, DescribeThisProcess(TimeSpan.FromMinutes(-5)));

        Assert.False(build.IsInUse);
    }

    private Task LinkBuildsFolderAsync()
    {
        string target = Path.Combine(folder.FullPath, "elsewhere");
        Directory.Move(BuildsFolder, target);
        return Links.CreateAsync(BuildsFolder, target);
    }

    private static string DescribeThisProcess(TimeSpan offset)
    {
        using Process process = Process.GetCurrentProcess();
        return string.Create(CultureInfo.InvariantCulture, $"{process.Id} {process.StartTime.ToUniversalTime() + offset:O}");
    }

    private string LockPath(Build build) => Path.Combine(LocksFolder, $"{build.Key}.lock");

    private Task WriteLockAsync(Build build, string contents) => File.WriteAllTextAsync(LockPath(build), contents, TestContext.Current.CancellationToken);

    private async Task<Build> CreateBuildAsync()
    {
        Base imported = await ImportAsync(new(("a.bin", [1], 0)));
        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken);
        return await new BuildRepository(DataFolder).GetOrCreateAsync(imported.Manifest, BuildKind.Folder, cancellationToken: TestContext.Current.CancellationToken);
    }

    private async Task<Base> ImportAsync(GameCubeImage image)
    {
        string path = Path.Combine(folder.FullPath, $"{Guid.NewGuid():N}.iso");
        await File.WriteAllBytesAsync(path, image.ToArray(), TestContext.Current.CancellationToken);
        return Assert.IsType<Imported>(await baseRepository.ImportAsync(path, cancellationToken: TestContext.Current.CancellationToken)).Base;
    }
}
