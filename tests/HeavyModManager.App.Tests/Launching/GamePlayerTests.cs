using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Launching;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Emulators;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Launching;
using HeavyModManager.Core.Settings;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests;

namespace HeavyModManager.App.Tests.Launching;

public sealed class GamePlayerTests : IDisposable
{
    private const string DataFolder = "the data folder";

    private readonly TempFolder folder = new();
    private readonly SettingsFile settings;
    private readonly List<GameSetup> launched = [];
    private readonly GameCard card = new(new("bfbb-gc-usa-01234567", "BFBB", new(Game.Bfbb, Platform.GameCube, Region.Usa, 0, "GQPE78"), new([])));
    private Func<LaunchResult> launch = () => new Launched(Task.CompletedTask, []);
    private string? picked;
    private Toast? toast;
    private DialogViewModel? dialog;
    private string? shownPage;

    public GamePlayerTests() => settings = new(Path.Combine(folder.FullPath, "settings.json"));

    public void Dispose() => folder.Dispose();

    private GamePlayer Create(string? dolphinPath = "Dolphin.exe")
    {
        settings.Save(new() { DataFolder = DataFolder, DolphinPath = dolphinPath });
        return new(
            DataFolder,
            (setup, _) =>
            {
                launched.Add(setup);
                return Task.FromResult(launch());
            },
            new(settings, () => Task.FromResult(picked), shown => toast = shown),
            shown => toast = shown,
            shown => dialog = shown,
            () => shownPage = "bases",
            () => shownPage = "settings",
            () => shownPage = "logs");
    }

    [Fact]
    public async Task Play_GameThatStarts_ShowsNothing()
    {
        bool wasStarting = false;
        launch = () =>
        {
            wasStarting = card.IsStarting;
            return new Launched(Task.CompletedTask, []);
        };

        await Create().PlayCommand.ExecuteAsync(card);

        Assert.Equal(card.Game.Id, Assert.Single(launched).Id);
        Assert.True(wasStarting);
        Assert.False(card.IsStarting);
        Assert.Null(toast);
        Assert.Null(dialog);
    }

    [Fact]
    public async Task Play_DolphinNeverChosen_AsksForItThenPlays()
    {
        GamePlayer player = Create(dolphinPath: null);
        picked = "chosen/Dolphin.exe";

        await player.PlayCommand.ExecuteAsync(card);
        Assert.Empty(launched);
        Assert.Equal(Strings.WhereIsDolphinTitle, dialog!.Title);
        Assert.NotNull(dialog.Link);
        dialog.Confirm();
        await player.PlayCommand.ExecutionTask!;

        Assert.Single(launched);
        Assert.Equal(new() { DataFolder = DataFolder, DolphinPath = picked }, settings.Load());
    }

    [Fact]
    public async Task Play_DolphinPickerCancelled_DoesNotPlay()
    {
        GamePlayer player = Create(dolphinPath: null);
        await player.PlayCommand.ExecuteAsync(card);

        dialog!.Confirm();

        Assert.Empty(launched);
        Assert.Null(settings.Load().DolphinPath);
    }

    [Fact]
    public async Task Play_DolphinMoved_ShowsWhereItWasAndPlaysAfterChoosing()
    {
        launch = () => new LaunchRefused(LaunchProblem.EmulatorMissing);
        GamePlayer player = Create("old/Dolphin.exe");
        await player.PlayCommand.ExecuteAsync(card);
        MessageViewModel message = Assert.IsType<MessageViewModel>(dialog);
        Assert.Equal("old/Dolphin.exe", message.Path);
        launch = () => new Launched(Task.CompletedTask, []);
        picked = "new/Dolphin.exe";

        message.Confirm();
        await player.PlayCommand.ExecutionTask!;

        Assert.Equal(2, launched.Count);
        Assert.Equal("new/Dolphin.exe", settings.Load().DolphinPath);
    }

    [Theory]
    [InlineData(LaunchProblem.EmulatorNotStarted, "logs", null)]
    [InlineData(LaunchProblem.UnsupportedSavesPath, "settings", DataFolder)]
    public async Task Play_Refused_OffersTheFix(LaunchProblem problem, string page, string? path)
    {
        launch = () => new LaunchRefused(problem);

        await Create().PlayCommand.ExecuteAsync(card);

        Assert.Equal(path, Assert.IsType<MessageViewModel>(dialog).Path);
        dialog.Confirm();
        Assert.Equal(page, shownPage);
    }

    [Fact]
    public async Task Play_FilesMissing_LeadsToTheBasesPage()
    {
        launch = () => new FilesMissing();

        await Create().PlayCommand.ExecuteAsync(card);

        Assert.Equal("Repair BFBB?", dialog!.Title);
        dialog.Confirm();
        Assert.Equal("bases", shownPage);
    }

    [Fact]
    public async Task Play_AlreadyRunning_SaysSo()
    {
        launch = () => new AlreadyRunning();

        await Create().PlayCommand.ExecuteAsync(card);

        Assert.Contains("already running", toast!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Play_SavesNotSeparate_WarnsWhenThePlayerComesBack()
    {
        launch = () => new Launched(Task.CompletedTask, [LaunchWarning.SavesNotSeparate]);

        await Create().PlayCommand.ExecuteAsync(card);

        Assert.True(toast!.IsImportant);
        Assert.False(toast.IsError);
    }

    [Fact]
    public async Task Play_DiskError_SaysWhyAndCanBeTriedAgain()
    {
        launch = () => throw new IOException("The disk is full.");

        await Create().PlayCommand.ExecuteAsync(card);

        Assert.True(toast!.IsError);
        Assert.Contains("The disk is full.", toast.Text, StringComparison.Ordinal);
        Assert.False(card.IsStarting);
    }

    [Fact]
    public void CanPlay_WhileGamesAreImported_DisablesPlay()
    {
        GamePlayer player = Create();

        player.CanPlay = false;

        Assert.False(player.PlayCommand.CanExecute(card));
    }
}
