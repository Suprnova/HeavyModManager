using Avalonia.Headless.XUnit;
using HeavyModManager.App.Bases;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Tests.Launching;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests;
using HeavyModManager.Core.Tests.Discs.GameCube;
using System.Security.Cryptography;

namespace HeavyModManager.App.Tests.Bases;

public sealed class BasesViewModelTests : IDisposable
{
    private const string DefaultName = "Battle for Bikini Bottom (GameCube, USA)";

    private readonly TempFolder folder = new();
    private readonly BasesViewModel bases;
    private Toast? toast;
    private DialogViewModel? dialog;
    private string? opened;

    public BasesViewModelTests() => bases = new(new(DataFolder, "about this folder", DisplayNames.GetDefaultName), DataFolder, shown => toast = shown, shown => dialog = shown, path => opened = path, TestPlayer.Create());

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task ImportAsync_UnexpectedException_ContinuesWithTheNextJob()
    {
        BaseRepository broken = new(Path.Combine(folder.FullPath, "broken"), "about this folder", (_, _) => throw new InvalidOperationException("unexpected"));
        BasesViewModel jobs = new(broken, folder.FullPath, _ => { }, _ => { }, _ => { }, TestPlayer.Create());
        string first = Path.Combine(folder.FullPath, "first.iso");
        string second = Path.Combine(folder.FullPath, "second.iso");
        await File.WriteAllBytesAsync(first, new GameCubeImage(("boot.HIP", [1, 2, 3], 0)).ToArray(), TestContext.Current.CancellationToken);
        File.Copy(first, second);

        await jobs.ImportAsync([first, second]);

        Assert.All(jobs.Jobs, job => Assert.NotNull(job.Error));
        Assert.False(jobs.IsBusy);
    }

    [Fact]
    public async Task LoadAsync_NoDataFolder_IsEmptyOnlyOnceRead()
    {
        Assert.False(bases.IsEmpty);

        await bases.LoadAsync();

        Assert.True(bases.IsEmpty);
    }

    [Fact]
    public async Task Import_DiscWithoutATitle_IsNamedAfterItsGamePlatformAndRegion()
    {
        await ImportAsync("My Game.iso", Image);

        BaseCard card = Assert.Single(bases.Bases!);
        Assert.Equal(DefaultName, card.Name);
        Assert.StartsWith("GameCube (USA)", card.Details, StringComparison.Ordinal);
        Assert.Contains("My Game.iso", card.Source, StringComparison.Ordinal);
        Assert.False(bases.IsEmpty);
        Assert.True(toast!.IsSuccess);
        Assert.Contains(DefaultName, toast.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_SameDiscTwice_KeepsTheFirst()
    {
        await ImportAsync("first.iso", Image);

        await ImportAsync("second.iso", Image);

        Assert.Contains("first.iso", Assert.Single(bases.Bases!).Source, StringComparison.Ordinal);
        Assert.Equal($"You already have \"{DefaultName}\".", toast!.Text);
    }

    [Fact]
    public async Task Import_FileThatIsNotADisc_ExplainsWhatIsSupported()
    {
        bool shown = false;
        bases.Jobs.CollectionChanged += (_, _) => shown |= bases.Jobs.Any(job => job.IsShown);
        bases.PropertyChanged += (_, _) => shown |= bases.IsBusy;

        await ImportAsync("notes.iso", [1, 2, 3]);

        Assert.False(shown);
        Assert.True(toast!.IsError);
        Assert.Equal(Strings.ImportUnsupportedFormat, toast.Text);
        Assert.True(bases.IsEmpty);
    }

    [Fact]
    public async Task Import_MissingFile_ShowsTheError()
    {
        await bases.ImportAsync([Path.Combine(folder.FullPath, "gone.iso")]);

        Assert.True(toast!.IsError);
        Assert.Null(bases.Bases);
    }

    [Fact]
    public async Task ImportCancel_WhileWaiting_SaysSoAndImportsNothing()
    {
        Task import;
        using (await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken))
        {
            string path = Path.Combine(folder.FullPath, "game.iso");
            await File.WriteAllBytesAsync(path, Image, TestContext.Current.CancellationToken);
            import = bases.ImportAsync([path]);
            await WaitForAsync(() => bases.IsBusy);

            bases.CloseJobCommand.Execute(bases.Jobs[0]);
            await import;
        }

        Assert.Empty(bases.Jobs);
        Assert.False(bases.IsBusy);
        await bases.LoadAsync();
        Assert.Equal(Strings.ImportCancelled, toast!.Text);
        Assert.True(bases.IsEmpty);
    }

    [AvaloniaFact]
    public async Task IsEmptyCardShown_WhileImporting_IsFalseUntilItEndsWithoutAGame()
    {
        await bases.LoadAsync();
        Assert.True(bases.IsEmptyCardShown);
        List<string?> changed = [];
        bases.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Task import;
        using (await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken))
        {
            import = bases.ImportAsync([await WriteAsync("game.iso", Image)]);
            await WaitForAsync(() => bases.IsBusy);
            Assert.False(bases.IsEmptyCardShown);
            Assert.Contains(nameof(BasesViewModel.IsEmptyCardShown), changed);

            bases.CloseJobCommand.Execute(bases.Jobs[0]);
            await import;
        }

        Assert.True(bases.IsEmptyCardShown);
    }

    [Fact]
    public async Task LoadAsync_LostRecord_ListsTheBaseAsUnreadable()
    {
        await ImportAsync("game.iso", Image);
        File.Delete(Path.Combine(DataFolder, "manifests", "bases", $"{bases.Bases![0].Id}.json"));

        await bases.LoadAsync();

        BaseCard card = Assert.Single(bases.Bases!);
        Assert.Equal(Strings.UnreadableBaseMissing, card.Problem);
        Assert.True(card.CanRepair);
        Assert.Empty(bases.Owned!);
        Assert.False(bases.IsEmpty);
    }

    [Fact]
    public async Task Repair_LostFiles_NeedsTheRightDisc()
    {
        await ImportAsync("game.iso", Image);
        await LoseFilesAsync();
        BaseCard damaged = Assert.Single(bases.Bases!);
        Assert.True(damaged.IsIncomplete);

        await ImportAsync("other.iso", OtherImage, damaged);
        Assert.Contains("isn't the right copy", toast!.Text, StringComparison.Ordinal);
        Assert.True(Assert.Single(bases.Bases!).CanRepair);

        await ImportAsync("copy.iso", Image, damaged);
        Assert.Equal($"\"{DefaultName}\" was repaired.", toast.Text);
        Assert.False(Assert.Single(bases.Bases!).CanRepair);
    }

    [Fact]
    public async Task Repair_WithAnExtractedFolder_RestoresTheFiles()
    {
        await ImportAsync("game.iso", Image);
        string extracted = Path.Combine(folder.FullPath, "extracted");
        Directory.Move(Path.Combine(DataFolder, "bases", bases.Bases![0].Id), extracted);
        File.Delete(new ObjectStore(DataFolder).GetPath(new(SHA256.HashData([1, 2, 3]))));
        await bases.LoadAsync();
        BaseCard damaged = Assert.Single(bases.Bases);
        Assert.True(damaged.CanRepair);

        await bases.ImportAsync([extracted], damaged);

        Assert.True(toast!.IsSuccess);
        Assert.False(Assert.Single(bases.Bases).CanRepair);
    }

    [AvaloniaFact]
    public async Task Import_SeveralFiles_RunsThemInOrderAndKeepsWhatFailed()
    {
        string[] sources = [await WriteAsync("first.iso", Image), await WriteAsync("notes.iso", [1, 2, 3]), await WriteAsync("second.iso", OtherImage)];

        await bases.ImportAsync(sources);

        Assert.Equal(2, bases.Bases!.Count);
        JobViewModel failed = Assert.Single(bases.Jobs);
        Assert.Equal(("notes.iso", Strings.ImportUnsupportedFormat, true), (failed.Name, failed.Error, failed.IsShown));
        Assert.False(bases.IsBusy);

        bases.CloseJobCommand.Execute(failed);
        Assert.Empty(bases.Jobs);
    }

    [AvaloniaFact]
    public async Task Import_WhileAnotherRuns_WaitsAndCanBeCancelledAlone()
    {
        string first = await WriteAsync("first.iso", Image), second = await WriteAsync("second.iso", OtherImage);
        Task imports;
        using (await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken))
        {
            imports = bases.ImportAsync([first]);
            _ = bases.ImportAsync([second]);
            Assert.Equal([true, false], bases.Jobs.Select(job => job.IsRunning));

            _ = bases.ImportAsync([Path.Combine(folder.FullPath, ".", "first.iso")]);
            Assert.Equal(2, bases.Jobs.Count);
            Assert.Contains("already being imported", toast!.Text, StringComparison.Ordinal);

            bases.CloseJobCommand.Execute(bases.Jobs[1]);
        }

        await imports;
        Assert.Contains("first.iso", Assert.Single(bases.Bases!).Source, StringComparison.Ordinal);
        Assert.Empty(bases.Jobs);
    }

    [AvaloniaFact]
    public async Task Import_FailedFileAgain_ReplacesItsCard()
    {
        string source = await WriteAsync("game.iso", [1, 2, 3]);
        await bases.ImportAsync([source, await WriteAsync("other.iso", OtherImage)]);
        Assert.Single(bases.Jobs);

        await ImportAsync("game.iso", Image);

        Assert.Empty(bases.Jobs);
        Assert.Equal(2, bases.Bases!.Count);
    }

    [Fact]
    public async Task OpenFolder_ChangedFile_OpensTheRealOneAndKeepsTheChange()
    {
        await ImportAsync("game.iso", Image);
        string files = Path.Combine(DataFolder, "bases", bases.Bases![0].Id);
        string changed = Path.Combine(files, "files", "boot.HIP");
        File.SetAttributes(changed, FileAttributes.Normal);
        File.Delete(changed);
        await File.WriteAllTextAsync(changed, "my edit", TestContext.Current.CancellationToken);

        await bases.OpenFolderCommand.ExecuteAsync(bases.Bases[0]);

        Assert.Equal(files, opened);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(changed, TestContext.Current.CancellationToken));
        Assert.Contains("recovered", toast!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenFolder_DeletedFolder_RestoresIt()
    {
        await ImportAsync("game.iso", Image);
        string files = Path.Combine(DataFolder, "bases", bases.Bases![0].Id);
        Directory.Move(files, Path.Combine(folder.FullPath, "deleted"));

        await bases.OpenFolderCommand.ExecuteAsync(bases.Bases[0]);

        Assert.Equal(files, opened);
        Assert.True(File.Exists(Path.Combine(files, "files", "boot.HIP")));
    }

    [Fact]
    public async Task OpenFolder_LostFiles_ExplainsInstead()
    {
        await ImportAsync("game.iso", Image);
        await LoseFilesAsync();

        await bases.OpenFolderCommand.ExecuteAsync(bases.Bases![0]);

        Assert.Null(opened);
        Assert.True(toast!.IsError);
        Assert.True(bases.Bases[0].CanRepair);
    }

    [Fact]
    public async Task Verify_IntactBase_SaysSo()
    {
        await ImportAsync("game.iso", Image);

        await bases.VerifyAsync(bases.Bases![0]);

        Assert.Equal($"\"{DefaultName}\" has no problems.", toast!.Text);
        Assert.Empty(bases.Jobs);
    }

    [Fact]
    public async Task Verify_DamagedFile_OffersARepair()
    {
        await ImportAsync("game.iso", Image);
        await DamageAsync();
        await bases.LoadAsync();
        Assert.False(bases.Bases![0].CanRepair);

        await bases.VerifyAsync(bases.Bases[0]);

        Assert.True(toast!.IsError);
        Assert.True(bases.Bases[0].CanRepair);
    }

    [Fact]
    public async Task Verify_DeletedFolder_RestoresIt()
    {
        await ImportAsync("game.iso", Image);
        string files = Path.Combine(DataFolder, "bases", bases.Bases![0].Id);
        Directory.Move(files, Path.Combine(folder.FullPath, "deleted"));

        await bases.VerifyAsync(bases.Bases[0]);

        Assert.True(toast!.IsSuccess);
        Assert.True(File.Exists(Path.Combine(files, "files", "boot.HIP")));
    }

    [AvaloniaFact]
    public async Task Verify_WhileAnotherJobRuns_WaitsOnceForItsTurn()
    {
        await ImportAsync("game.iso", Image);
        Task jobs;
        using (await DataFolderLock.AcquireAsync(DataFolder, TestContext.Current.CancellationToken))
        {
            jobs = bases.ImportAsync([await WriteAsync("other.iso", OtherImage)]);
            await WaitForAsync(() => bases.IsBusy);
            Assert.False(bases.RemoveCommand.CanExecute(bases.Bases![0]));

            bases.VerifyCommand.Execute(bases.Bases[0]);
            bases.VerifyCommand.Execute(bases.Bases[0]);

            Assert.Equal([Strings.ImportRunning, Strings.JobWaiting], bases.Jobs.Select(job => job.Status));
            Assert.Contains("already being verified", toast!.Text, StringComparison.Ordinal);
        }

        await jobs;
        Assert.Empty(bases.Jobs);
        Assert.Contains("no problems", toast.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadAsync_BasesThatShareFiles_ShowsHowMuch()
    {
        const int megabyte = 1024 * 1024;
        byte[] shared = new byte[5 * megabyte];
        await ImportAsync("first.iso", new GameCubeImage(("shared.HIP", shared, 0)).ToArray());
        await ImportAsync("second.iso", new GameCubeImage(("shared.HIP", shared, 0), ("own.HIP", [.. Enumerable.Repeat((byte)1, 2 * megabyte)], 0)).ToArray());

        BaseCard second = bases.Bases!.Single(card => card.Source!.Contains("second", StringComparison.Ordinal));
        Assert.Equal("GameCube (USA) · 8 MB · 6 MB shared with other games", second.Details);
        Assert.Contains("8 MB", bases.DataFolderCaption, StringComparison.Ordinal);
        bases.RemoveCommand.Execute(second);
        Assert.Contains("frees 3 MB. The other 6 MB is shared", Assert.IsType<MessageViewModel>(dialog).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadAsync_UnreadableBase_DoesNotGuessWhatIsShared()
    {
        await ImportAsync("game.iso", Image);
        await ImportAsync("other.iso", OtherImage);
        File.Delete(Path.Combine(DataFolder, "manifests", "bases", $"{bases.Bases![0].Id}.json"));

        await bases.LoadAsync();

        Assert.All(bases.Bases!, card => Assert.Equal((null, null), (card.SharedSize, card.FreedSize)));
        Assert.Equal(Strings.BasesDataFolder, bases.DataFolderCaption);
    }

    [Fact]
    public async Task Remove_Base_DeletesItOnlyOnceConfirmed()
    {
        await ImportAsync("game.iso", Image);

        bases.RemoveCommand.Execute(bases.Bases![0]);
        Assert.Null(bases.DeleteCommand.ExecutionTask);
        dialog!.Confirm();
        await bases.DeleteCommand.ExecutionTask!;

        Assert.True(bases.IsEmpty);
        Assert.True(toast!.IsSuccess);
        Assert.True(File.Exists(Path.Combine(folder.FullPath, "game.iso")));
    }

    // The same size, so only reading the file finds it.
    private async Task DamageAsync()
    {
        string stored = new ObjectStore(DataFolder).GetPath(new(SHA256.HashData([1, 2, 3])));
        foreach (string file in new[] { stored, Path.Combine(DataFolder, "bases", bases.Bases![0].Id, "files", "boot.HIP") })
        {
            File.Delete(file);
            await File.WriteAllBytesAsync(file, [9, 9, 9], TestContext.Current.CancellationToken);
        }
    }

    private async Task LoseFilesAsync()
    {
        string moved = Path.Combine(folder.FullPath, "lost");
        Directory.CreateDirectory(moved);
        foreach (string name in new[] { "objects", "bases" })
            Directory.Move(Path.Combine(DataFolder, name), Path.Combine(moved, name));

        await bases.LoadAsync();
    }

    private static byte[] OtherImage => new GameCubeImage(("boot.HIP", [4, 5, 6], 0)).ToArray();

    private static byte[] Image => new GameCubeImage(("boot.HIP", [1, 2, 3], 0)).ToArray();

    private static async Task WaitForAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition())
            await Task.Delay(10, timeout.Token);
    }

    private Task ImportAsync(string name, byte[] contents, BaseCard? repairs = null) => ImportAsync(WriteAsync(name, contents), repairs);

    private async Task ImportAsync(Task<string> source, BaseCard? repairs) => await bases.ImportAsync([await source], repairs);

    private async Task<string> WriteAsync(string name, byte[] contents)
    {
        string path = Path.Combine(folder.FullPath, name);
        await File.WriteAllBytesAsync(path, contents, TestContext.Current.CancellationToken);
        return path;
    }
}
