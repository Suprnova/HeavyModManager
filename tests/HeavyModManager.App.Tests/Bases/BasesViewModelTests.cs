using HeavyModManager.App.Bases;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests;
using HeavyModManager.Core.Tests.Discs;

namespace HeavyModManager.App.Tests.Bases;

public sealed class BasesViewModelTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly BasesViewModel bases;
    private Toast? toast;
    private DialogViewModel? dialog;

    public BasesViewModelTests() => bases = new(new(DataFolder, "about this folder"), DataFolder, shown => toast = shown, shown => dialog = shown);

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task LoadAsync_NoDataFolder_IsEmptyOnlyOnceRead()
    {
        Assert.False(bases.IsEmpty);

        await bases.LoadAsync();

        Assert.True(bases.IsEmpty);
    }

    [Fact]
    public async Task Import_DiscWithoutATitle_IsNamedAfterItsGame()
    {
        await ImportAsync("My Game.iso", Image);

        BaseCard card = Assert.Single(bases.Bases!);
        Assert.Equal(Strings.GameBfbb, card.Name);
        Assert.StartsWith("GameCube (USA)", card.Details, StringComparison.Ordinal);
        Assert.Contains("My Game.iso", card.Source, StringComparison.Ordinal);
        Assert.False(bases.IsEmpty);
        Assert.True(toast!.IsSuccess);
        Assert.Contains(Strings.GameBfbb, toast.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_SameDiscTwice_KeepsTheFirst()
    {
        await ImportAsync("first.iso", Image);

        await ImportAsync("second.iso", Image);

        Assert.Contains("first.iso", Assert.Single(bases.Bases!).Source, StringComparison.Ordinal);
        Assert.Equal($"You already have \"{Strings.GameBfbb}\".", toast!.Text);
    }

    [Fact]
    public async Task Import_FileThatIsNotADisc_ExplainsWhatIsSupported()
    {
        bool shown = false;
        bases.PropertyChanged += (_, _) => bases.Import?.PropertyChanged += (_, e) => shown |= bases.Import is { IsShown: true };

        await ImportAsync("notes.iso", [1, 2, 3]);

        Assert.False(shown);
        Assert.True(toast!.IsError);
        Assert.Equal(Strings.ImportUnsupportedFormat, toast.Text);
        Assert.True(bases.IsEmpty);
    }

    [Fact]
    public async Task Import_MissingFile_ShowsTheError()
    {
        await bases.ImportAsync(Path.Combine(folder.FullPath, "gone.iso"));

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
            import = bases.ImportAsync(path);
            await WaitForAsync(() => bases.Import is { IsShown: true });

            bases.CancelImportCommand.Execute(null);
            await import;
        }

        Assert.Null(bases.Import);
        await bases.LoadAsync();
        Assert.Equal(Strings.ImportCancelled, toast!.Text);
        Assert.True(bases.IsEmpty);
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
    public async Task Import_LostFiles_AreRepairedByTheSameDiscOnly()
    {
        await ImportAsync("game.iso", Image);
        await LoseFilesAsync();
        BaseCard damaged = Assert.Single(bases.Bases!);
        Assert.True(damaged.IsIncomplete);

        await ImportAsync("other.iso", OtherImage, damaged);
        Assert.True(toast!.IsError);
        Assert.Equal(2, bases.Bases!.Count);
        Assert.Contains(bases.Bases, card => card.CanRepair);

        await ImportAsync("copy.iso", Image, damaged);
        Assert.Equal($"\"{Strings.GameBfbb}\" was repaired.", toast.Text);
        Assert.DoesNotContain(bases.Bases, card => card.CanRepair);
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

    private async Task ImportAsync(string name, byte[] contents, BaseCard? repairs = null)
    {
        string path = Path.Combine(folder.FullPath, name);
        await File.WriteAllBytesAsync(path, contents, TestContext.Current.CancellationToken);
        await bases.ImportAsync(path, repairs);
    }
}
