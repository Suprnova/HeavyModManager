using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Settings;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Settings;
using HeavyModManager.Core.Tests;
using HeavyModManager.Core.Tests.Discs.GameCube;

namespace HeavyModManager.App.Tests.Settings;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly BaseRepository repository;
    private readonly SettingsFile settings;
    private readonly SettingsViewModel viewModel;
    private Toast? toast;
    private DialogViewModel? dialog;
    private string? reopened;
    private string? opened;
    private string? picked;

    public SettingsViewModelTests()
    {
        repository = new(DataFolder, "about this folder", DisplayNames.GetDefaultName);
        settings = new(Path.Combine(folder.FullPath, "settings.json"));
        viewModel = Create(new());
    }

    private string DataFolder => Path.Combine(folder.FullPath, "data");

    private string NewFolder => Path.Combine(folder.FullPath, "new");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task ChooseDolphin_File_ShowsAndRemembersIt()
    {
        settings.Save(new() { DataFolder = DataFolder });
        picked = "Dolphin.exe";

        await viewModel.ChooseDolphinCommand.ExecuteAsync(null);

        Assert.Equal(picked, viewModel.Dolphin.Path);
        Assert.Equal(new() { DataFolder = DataFolder, DolphinPath = picked }, settings.Load());
    }

    [Fact]
    public async Task ChooseDolphin_SettingsNotWritable_SaysSoAndStillUsesIt()
    {
        Directory.CreateDirectory(Path.Combine(folder.FullPath, "settings.json.new"));
        picked = "Dolphin.exe";

        await viewModel.ChooseDolphinCommand.ExecuteAsync(null);

        Assert.Equal(picked, viewModel.Dolphin.Path);
        Assert.True(toast!.IsError);
    }

    [Fact]
    public void ShowsMainWindow_Changed_IsRememberedWithoutLosingOtherSettings()
    {
        settings.Save(new() { DataFolder = DataFolder, DolphinPath = "Dolphin.exe" });

        viewModel.Dolphin.ShowsMainWindow = true;

        Assert.Equal(new() { DataFolder = DataFolder, DolphinPath = "Dolphin.exe", ShowsDolphinWindow = true }, settings.Load());
    }

    [Fact]
    public async Task OpenDolphin_Missing_SaysSo()
    {
        picked = Path.Combine(folder.FullPath, "missing", "Dolphin.exe");
        await viewModel.ChooseDolphinCommand.ExecuteAsync(null);

        viewModel.OpenDolphinCommand.Execute(null);

        Assert.True(toast!.IsError);
    }

    [Fact]
    public void ExplainDolphinWindow_ShowsBothChoices()
    {
        viewModel.ExplainDolphinWindowCommand.Execute(null);

        string message = Assert.IsType<MessageViewModel>(dialog).Message;
        Assert.Contains(Strings.SettingsDolphinGameOnly, message, StringComparison.Ordinal);
        Assert.Contains(Strings.SettingsDolphinFull, message, StringComparison.Ordinal);
    }

    [Fact]
    public void OpenDataFolder_OpensIt()
    {
        viewModel.OpenDataFolderCommand.Execute(null);

        Assert.Equal(DataFolder, opened);
    }

    [Fact]
    public async Task ChooseFolder_FolderWithOtherFiles_AsksAboutANewOneInside()
    {
        await ImportAsync();
        Directory.CreateDirectory(Path.Combine(NewFolder, "photos"));

        await viewModel.ChooseFolderAsync(NewFolder);

        MessageViewModel question = Assert.IsType<MessageViewModel>(dialog);
        Assert.Equal(Path.Combine(NewFolder, "HeavyModManager"), question.Message);
        Assert.Null(toast);
        Assert.True(Directory.Exists(DataFolder));
    }

    [Fact]
    public async Task ChooseFolder_CurrentFolder_SaysSo()
    {
        await ImportAsync();

        await viewModel.ChooseFolderAsync(DataFolder);

        Assert.Equal(Strings.MoveSameFolder, toast!.Text);
        Assert.Null(dialog);
    }

    [Fact]
    public async Task ChooseFolder_InsideTheCurrentFolder_IsRefused()
    {
        await ImportAsync();

        await viewModel.ChooseFolderAsync(Path.Combine(DataFolder, "bases"));

        Assert.Equal(Strings.MoveInsideItself, toast!.Text);
        Assert.Null(dialog);
    }

    [Fact]
    public async Task ChooseFolder_LinkInTheCurrentFolder_IsRefused()
    {
        await ImportAsync();
        string outside = Path.GetFullPath(Path.Combine(folder.FullPath, "outside"));
        Directory.CreateDirectory(outside);
        await Links.CreateAsync(Path.GetFullPath(Path.Combine(DataFolder, "saves")), outside);

        await viewModel.ChooseFolderAsync(NewFolder);

        Assert.Equal(Strings.MoveHasLinks, toast!.Text);
        Assert.Null(dialog);
    }

    [Fact]
    public async Task ChooseFolder_FolderWithOtherSaves_IsRefused()
    {
        await ImportAsync();
        foreach (string dataFolder in new[] { DataFolder, Path.Combine(NewFolder, "HeavyModManager") })
        {
            Directory.CreateDirectory(Path.Combine(dataFolder, "saves"));
            await File.WriteAllTextAsync(Path.Combine(dataFolder, "saves", "save.gci"), dataFolder, TestContext.Current.CancellationToken);
        }

        await viewModel.ChooseFolderAsync(NewFolder);

        Assert.Equal(Strings.MoveHasOtherFiles, toast!.Text);
        Assert.Null(dialog);
    }

    [Fact]
    public async Task ChooseFolder_SlowDrive_DoesNotBlock()
    {
        await ImportAsync();
        using SlowDrive drive = new();
        SettingsViewModel slow = Create(new(null, folder.FullPath, drive));

        Task choosing = slow.ChooseFolderAsync(NewFolder);

        Assert.False(choosing.IsCompleted);
        Assert.False(slow.CanChooseFolder);
        drive.Respond();
        await choosing;
        Assert.IsType<MessageViewModel>(dialog);
        Assert.True(slow.CanChooseFolder);
    }

    [Fact]
    public async Task MoveAsync_Succeeds_SavesTheFolderAndReopens()
    {
        await ImportAsync();

        await viewModel.MoveAsync(NewFolder);

        Assert.Equal(NewFolder, reopened);
        Assert.Equal(NewFolder, settings.Load().DataFolder);
        Assert.True(toast!.IsSuccess);
        Assert.False(Directory.Exists(DataFolder));
    }

    [Fact]
    public async Task MoveAsync_UnexpectedException_ClosesTheDialog()
    {
        await ImportAsync();

        await viewModel.MoveAsync(Path.Combine(DataFolder, "inside"));

        Assert.True(toast!.IsError);
        Assert.Null(dialog);
    }

    [Fact]
    public async Task MoveAsync_SettingsCannotBeSaved_ChangesNothing()
    {
        await ImportAsync();
        Directory.CreateDirectory(Path.Combine(folder.FullPath, "settings.json"));

        await viewModel.MoveAsync(NewFolder);

        Assert.True(toast!.IsError);
        Assert.Null(dialog);
        Assert.Null(reopened);
        Assert.Single(repository.Load().Bases);
        Assert.False(Directory.Exists(NewFolder));
    }

    private SettingsViewModel Create(DataFolderLocator locator) => new(
        repository, DataFolder, locator, settings, new(settings, () => Task.FromResult(picked), shown => toast = shown),
        () => { }, path => opened = path, shown => toast = shown, shown => dialog = shown, (path, shown) => (reopened, toast) = (path, shown));

    private async Task ImportAsync()
    {
        string disc = Path.Combine(folder.FullPath, "game.iso");
        await File.WriteAllBytesAsync(disc, new GameCubeImage(("boot.HIP", [1, 2, 3], 0)).ToArray(), TestContext.Current.CancellationToken);
        await repository.ImportAsync(disc, cancellationToken: TestContext.Current.CancellationToken);
    }
}
