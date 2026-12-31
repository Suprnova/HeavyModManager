using HeavyModManager.App.Lang;
using HeavyModManager.App.Onboarding;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Settings;
using HeavyModManager.Core.Tests;
using HeavyModManager.Core.Tests.Discs.GameCube;

namespace HeavyModManager.App.Tests.Onboarding;

public sealed class MissingFolderViewModelTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly SettingsFile settings;
    private readonly MissingFolderViewModel viewModel;
    private readonly List<string> finished = [];

    public MissingFolderViewModelTests()
    {
        settings = new(Path.Combine(folder.FullPath, "settings.json"));
        settings.Save(new() { DataFolder = Missing });
        viewModel = new(new(), settings, Missing, finished.Add, () => { });
    }

    private string Missing => Path.Combine(folder.FullPath, "missing");

    private string Renamed => Path.Combine(folder.FullPath, "renamed");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task Retry_FolderIsBack_UsesIt()
    {
        Directory.CreateDirectory(Missing);

        await viewModel.RetryCommand.ExecuteAsync(null);

        Assert.Equal([Missing], finished);
    }

    [Fact]
    public async Task Retry_StillMissing_SaysSo()
    {
        await viewModel.RetryCommand.ExecuteAsync(null);

        Assert.Equal(Strings.MissingFolderStillMissing, viewModel.Notice);
        Assert.Empty(finished);
    }

    [Fact]
    public async Task Choose_RenamedDataFolder_SavesAndUsesIt()
    {
        await ImportAsync(Renamed);

        await viewModel.ChooseAsync(Renamed);

        Assert.Equal([Renamed], finished);
        Assert.Equal(Renamed, settings.Load().DataFolder);
    }

    [Fact]
    public async Task Choose_FolderWithoutGames_ExplainsAndChangesNothing()
    {
        Directory.CreateDirectory(Renamed);

        await viewModel.ChooseAsync(Renamed);

        Assert.Contains(Renamed, viewModel.Notice, StringComparison.Ordinal);
        Assert.Empty(finished);
        Assert.Equal(Missing, settings.Load().DataFolder);
    }

    [Fact]
    public async Task Retry_SlowDrive_DoesNotBlock()
    {
        using SlowDrive drive = new();
        MissingFolderViewModel slow = new(new(folder.FullPath, folder.FullPath, drive), settings, Missing, finished.Add, () => { });

        Task retrying = slow.RetryCommand.ExecuteAsync(null);

        Assert.False(retrying.IsCompleted);
        Assert.False(slow.StartOverCommand.CanExecute(null));
        drive.Respond();
        await retrying;
        Assert.Equal(Strings.MissingFolderStillMissing, slow.Notice);
        Assert.True(slow.StartOverCommand.CanExecute(null));
    }

    [Fact]
    public async Task Retry_TakesLong_ShowsThatItIsLooking()
    {
        using SlowDrive drive = new();
        MissingFolderViewModel slow = new(new(folder.FullPath, folder.FullPath, drive), settings, Missing, finished.Add, () => { });
        TaskCompletionSource looking = new();
        slow.PropertyChanged += (_, _) =>
        {
            if (slow.IsLooking)
                looking.TrySetResult();
        };

        Task retrying = slow.RetryCommand.ExecuteAsync(null);
        await looking.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);

        Assert.Null(slow.Notice);
        drive.Respond();
        await retrying;
        Assert.False(slow.IsLooking);
        Assert.Equal(Strings.MissingFolderStillMissing, slow.Notice);
    }

    [Fact]
    public async Task WaitForAsync_FolderIsFoundLate_UsesIt()
    {
        TaskCompletionSource<string?> finding = new();

        Task waiting = viewModel.WaitForAsync(finding.Task);
        Assert.True(viewModel.IsLooking);
        Assert.False(viewModel.IsIdle);
        finding.SetResult(Missing);
        await waiting;

        Assert.Equal([Missing], finished);
    }

    [Fact]
    public async Task WaitForAsync_FolderIsNotFound_ExplainsWithoutANotice()
    {
        TaskCompletionSource<string?> finding = new();

        Task waiting = viewModel.WaitForAsync(finding.Task);
        finding.SetResult(null);
        await waiting;

        Assert.False(viewModel.IsLooking);
        Assert.True(viewModel.IsIdle);
        Assert.Null(viewModel.Notice);
        Assert.Empty(finished);
    }

    private async Task ImportAsync(string dataFolder)
    {
        string disc = Path.Combine(folder.FullPath, "game.iso");
        await File.WriteAllBytesAsync(disc, new GameCubeImage(("boot.HIP", [1, 2, 3], 0)).ToArray(), TestContext.Current.CancellationToken);
        await new BaseRepository(dataFolder, "about this folder", DisplayNames.GetDefaultName).ImportAsync(disc, cancellationToken: TestContext.Current.CancellationToken);
    }
}
