using HeavyModManager.Core.Settings;
using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Tests.Settings;

public sealed class DataFolderLocatorTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly string appFolder;
    private readonly string localFolder;
    private readonly DataFolderLocator locator;

    public DataFolderLocatorTests()
    {
        appFolder = Directory.CreateDirectory(Path.Combine(folder.FullPath, "app")).FullName;
        localFolder = Path.Combine(folder.FullPath, "local", "HeavyModManager");
        locator = new(appFolder, localFolder, []);
    }

    private string AppData => Path.Combine(appFolder, "data");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void Suggest_WritableAppFolder_IsNextToTheApp()
    {
        Assert.Equal(new(AppData, null), locator.Suggest());
        Assert.Empty(Directory.GetFileSystemEntries(appFolder));
    }

    [Fact]
    public void Suggest_SyncedAppFolder_IsTheLocalFolder() =>
        Assert.Equal(new(localFolder, DataFolderProblem.Synced), new DataFolderLocator(appFolder, localFolder, [folder.FullPath]).Suggest());

    [Fact]
    public void Suggest_AppFolderThatCannotBeWritten_IsTheLocalFolder()
    {
        // Not a folder without permissions, because an administrator can write there anyway.
        string missingDrive = OperatingSystem.IsWindows() ? @"\\?\Volume{00000000-0000-0000-0000-000000000000}\app" : "/proc/app";

        Assert.Equal(new(localFolder, DataFolderProblem.NotWritable), new DataFolderLocator(missingDrive, localFolder, []).Suggest());
    }

    [Fact]
    public void Suggest_NoAppFolder_IsTheLocalFolder() =>
        Assert.Equal(new(localFolder, null), new DataFolderLocator(null, localFolder, []).Suggest());

    [Theory]
    [InlineData("OneDrive/Desktop/data", DataFolderProblem.Synced)]
    [InlineData("OneDrive", DataFolderProblem.Synced)]
    [InlineData("OneDrive - Backup/data", null)]
    [InlineData("data", null)]
    public void Check_FolderNearASyncedOne_FindsOnlyTheOnesInside(string path, DataFolderProblem? problem)
    {
        DataFolderLocator synced = new(appFolder, localFolder, [Path.Combine(folder.FullPath, "OneDrive")]);

        Assert.Equal(problem, synced.Check(Path.Combine(folder.FullPath, path)));
    }

    [Fact]
    public void Find_SavedFolder_IsUsedEvenWhenEmpty()
    {
        string saved = Directory.CreateDirectory(Path.Combine(folder.FullPath, "saved")).FullName;
        Use(AppData);

        Assert.Equal(saved, locator.Find(saved));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("gone")]
    public void Find_AppMovedWithItsData_FindsTheDataNextToIt(string? saved)
    {
        Use(AppData);

        Assert.Equal(AppData, locator.Find(saved is null ? null : Path.Combine(folder.FullPath, saved)));
    }

    [Fact]
    public void Find_UnusedFolderNextToTheApp_IsNotFound()
    {
        Directory.CreateDirectory(AppData);

        Assert.Null(locator.Find(null));
    }

    [Fact]
    public void Resolve_NewOrEmptyFolder_IsUsedItself()
    {
        string empty = Directory.CreateDirectory(Path.Combine(folder.FullPath, "empty")).FullName;

        Assert.Equal(empty, locator.Resolve(empty + Path.DirectorySeparatorChar));
        Assert.Equal(AppData, locator.Resolve(AppData));
    }

    [Fact]
    public void Resolve_FolderWithOtherFiles_IsAFolderInsideIt()
    {
        string games = Directory.CreateDirectory(Path.Combine(folder.FullPath, "games")).FullName;
        File.WriteAllText(Path.Combine(games, "game.iso"), "");

        Assert.Equal(Path.Combine(games, "HeavyModManager"), locator.Resolve(games));
    }

    [Fact]
    public void Resolve_AppFolder_IsTheSuggestedFolder()
    {
        File.WriteAllText(Path.Combine(appFolder, "HeavyModManager.exe"), "");

        Assert.Equal(locator.Suggest().Path, locator.Resolve(appFolder + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void Resolve_LocalFolderWithTheSettings_IsUsedItself()
    {
        Directory.CreateDirectory(localFolder);
        File.WriteAllText(Path.Combine(localFolder, "settings.json"), "{}");

        Assert.Equal(localFolder, locator.Resolve(localFolder));
    }

    [Fact]
    public void Resolve_DriveRoot_IsAFolderInsideIt()
    {
        string root = Path.GetPathRoot(folder.FullPath)!;

        Assert.Equal(Path.Combine(root, "HeavyModManager"), locator.Resolve(root));
    }

    [Fact]
    public void Resolve_ExistingDataFolder_IsUsedItself()
    {
        Use(AppData);

        Assert.Equal(AppData, locator.Resolve(AppData));
    }

    private static void Use(string dataFolder)
    {
        using DataFolderLock? used = DataFolderLock.TryAcquire(dataFolder);
    }
}
