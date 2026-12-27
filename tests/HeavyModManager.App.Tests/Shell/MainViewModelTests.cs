using HeavyModManager.App.Bases;
using HeavyModManager.App.Creator;
using HeavyModManager.App.Dialogs;
using HeavyModManager.App.Home;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Library;
using HeavyModManager.App.Settings;
using HeavyModManager.App.Shell;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Settings;
using HeavyModManager.Core.Tests;
using HeavyModManager.Core.Tests.Discs.GameCube;

namespace HeavyModManager.App.Tests.Shell;

public sealed class MainViewModelTests : IDisposable
{
    private readonly TempFolder folder = new();
    private readonly BaseRepository repository;
    private readonly MainViewModel viewModel;

    public MainViewModelTests()
    {
        string dataFolder = Path.Combine(folder.FullPath, "data");
        repository = new(dataFolder, "about this folder", DisplayNames.GetDefaultName);
        viewModel = Create();
    }

    private MainViewModel Create() => new(
        repository, Path.Combine(folder.FullPath, "data"), new(), new(Path.Combine(folder.FullPath, "settings.json")), (_, _) => { }, () => Task.FromResult<string?>(null));

    public void Dispose() => folder.Dispose();

    private NavItem ItemFor(Type pageType) =>
        viewModel.PrimaryItems.Concat(viewModel.SecondaryItems).Single(item => item.Page.GetType() == pageType);

    [Fact]
    public void Games_InPicker_ListEveryGameButUnknown() =>
        Assert.Equal(Enum.GetValues<Game>().Where(game => game is not Game.Unknown), viewModel.GamePicker.Games.Select(choice => choice.Value));

    [Fact]
    public void Platforms_InPicker_ListEveryPlatformButUnknown() =>
        Assert.Equal(Enum.GetValues<Platform>().Where(platform => platform is not Platform.Unknown), viewModel.GamePicker.Platforms.Select(choice => choice.Value));

    [Theory]
    [InlineData(typeof(HomeViewModel), true)]
    [InlineData(typeof(LibraryViewModel), true)]
    [InlineData(typeof(CreatorViewModel), false)]
    [InlineData(typeof(BasesViewModel), false)]
    [InlineData(typeof(SettingsViewModel), false)]
    public void Navigate_ToPage_ShowsTopBarOnlyOnGamePages(Type pageType, bool hasTopBar)
    {
        viewModel.NavigateCommand.Execute(ItemFor(pageType));

        Assert.Equal(hasTopBar, viewModel.HasTopBar);
    }

    [Theory]
    [InlineData(typeof(HomeViewModel), true)]
    [InlineData(typeof(LibraryViewModel), false)]
    [InlineData(typeof(SettingsViewModel), false)]
    public void Navigate_ToPage_ShowsSearchOnlyOnHome(Type pageType, bool hasSearch)
    {
        viewModel.NavigateCommand.Execute(ItemFor(pageType));

        Assert.Equal(hasSearch, viewModel.HasSearch);
    }

    [Fact]
    public async Task StartAsync_NoBases_OpensTheBasesPage()
    {
        await viewModel.StartAsync();

        Assert.IsType<BasesViewModel>(viewModel.CurrentPage);
    }

    [Fact]
    public void Navigate_WithAToast_ClosesIt()
    {
        viewModel.ShowToast(new("message", ToastKind.Info));
        Assert.True(viewModel.IsToastOpen);

        viewModel.NavigateCommand.Execute(ItemFor(typeof(LibraryViewModel)));

        Assert.False(viewModel.IsToastOpen);
    }

    [Fact]
    public async Task StartAsync_WithABase_StaysOnHome()
    {
        await StartWithAsync("GQPE78");

        Assert.IsType<HomeViewModel>(viewModel.CurrentPage);
    }

    [Fact]
    public async Task StartAsync_BaseWithoutItsRecord_SaysItNeedsRepair()
    {
        await StartWithAsync("GQPE78");
        Assert.False(viewModel.IsToastOpen);
        string record = Directory.GetFiles(Path.Combine(folder.FullPath, "data", "manifests", "bases")).Single();
        await File.WriteAllTextAsync(record, "broken", TestContext.Current.CancellationToken);

        await viewModel.StartAsync();

        Assert.True(viewModel.IsToastOpen);
        Assert.Contains("needs repair", viewModel.Toast!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowUnexpectedError_OffersTheLogs()
    {
        viewModel.ShowUnexpectedError();

        Assert.Equal(Strings.OpenLogs, viewModel.Dialog!.ConfirmLabel);
    }

    [Fact]
    public async Task StartAsync_AfterAMove_ReturnsToSettingsAndSaysSo()
    {
        Toast moved = new("moved", ToastKind.Success);

        await viewModel.StartAsync(moved);

        Assert.IsType<SettingsViewModel>(viewModel.CurrentPage);
        Assert.Same(moved, viewModel.Toast);
        Assert.True(viewModel.IsToastOpen);
    }

    [Theory]
    [InlineData(nameof(MainViewModel.HasTopBar))]
    [InlineData(nameof(MainViewModel.HasSearch))]
    public void Navigate_ToAnotherPage_RaisesPropertyChanged(string propertyName)
    {
        List<string?> changed = [];
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.NavigateCommand.Execute(ItemFor(typeof(SettingsViewModel)));

        Assert.Contains(propertyName, changed);
    }

    [Fact]
    public async Task StartAsync_WithABaseOfAnotherGame_SelectsItAndMarksTheRest()
    {
        await StartWithAsync("GGVE78");

        Assert.Equal(Game.Movie, viewModel.GamePicker.SelectedGame!.Value);
        Assert.Equal([Game.Movie], viewModel.GamePicker.Games.Where(choice => !choice.IsMissing).Select(choice => choice.Value));
        Assert.Equal([Platform.GameCube], viewModel.GamePicker.Platforms.Where(choice => !choice.IsMissing).Select(choice => choice.Value));
    }

    [Fact]
    public async Task Play_DolphinMissing_PreparesTheGameAndAsksForDolphin()
    {
        string dolphin = Path.Combine(folder.FullPath, "Dolphin.exe");
        new SettingsFile(Path.Combine(folder.FullPath, "settings.json")).Save(new() { DolphinPath = dolphin });
        MainViewModel withDolphin = Create();
        await StartWithAsync("GQPE78", withDolphin);
        HomeViewModel home = (HomeViewModel)withDolphin.Home.Page;

        await home.Player.PlayCommand.ExecuteAsync(home.FullGames![0]);

        Assert.Equal(dolphin, Assert.IsType<MessageViewModel>(withDolphin.Dialog).Path);
        Assert.NotEmpty(Directory.GetDirectories(Path.Combine(folder.FullPath, "data", "builds")));
    }

    [Fact]
    public async Task Home_ShowsTheSelectedGamesBases()
    {
        HomeViewModel home = (HomeViewModel)viewModel.Home.Page;
        await viewModel.StartAsync();
        Assert.True(home.IsEmpty);

        await StartWithAsync("GGVE78");
        await StartWithAsync("GQPE78");
        Assert.Equal(Game.Movie, Assert.Single(home.FullGames!).Game.Disc.Game);

        viewModel.GamePicker.SelectedGame = viewModel.GamePicker.Games.Single(choice => choice.Value is Game.Bfbb);
        Assert.Equal(Game.Bfbb, Assert.Single(home.FullGames!).Game.Disc.Game);
    }

    [Fact]
    public async Task SelectedGame_WithoutABase_OffersToImportItInstead()
    {
        await StartWithAsync("GQPE78");

        viewModel.GamePicker.SelectedGame = viewModel.GamePicker.Games.Single(choice => choice.Value is Game.Movie);

        Assert.Equal(Game.Bfbb, viewModel.GamePicker.SelectedGame!.Value);
        Assert.IsType<HomeViewModel>(viewModel.CurrentPage);
        Assert.Contains("The SpongeBob SquarePants Movie", viewModel.Dialog!.Title, StringComparison.Ordinal);
        viewModel.ConfirmDialogCommand.Execute(null);
        Assert.Null(viewModel.Dialog);
        Assert.IsType<BasesViewModel>(viewModel.CurrentPage);
    }

    [Fact]
    public async Task SelectedPlatform_ThatCannotBeImported_OnlySaysSo()
    {
        await StartWithAsync("GQPE78");

        viewModel.GamePicker.SelectedPlatform = viewModel.GamePicker.Platforms.Single(choice => choice.Value is Platform.Xbox);

        Assert.Equal(Platform.GameCube, viewModel.GamePicker.SelectedPlatform!.Value);
        Assert.Null(viewModel.Dialog!.ConfirmLabel);
    }

    [Fact]
    public async Task SelectedGame_NoBases_IsEmptyAndEveryGameOffersImport()
    {
        await viewModel.StartAsync();
        Assert.Null(viewModel.GamePicker.SelectedGame);
        Assert.Null(viewModel.GamePicker.SelectedPlatform);

        foreach (Choice<Game> game in viewModel.GamePicker.Games)
        {
            viewModel.GamePicker.SelectedGame = game;

            Assert.Equal($"Import {game.Name}?", viewModel.Dialog!.Title);
            Assert.Null(viewModel.GamePicker.SelectedGame);
        }
    }

    [Fact]
    public async Task SelectedPlatform_NoBases_OffersToImportAnyGame()
    {
        await viewModel.StartAsync();

        viewModel.GamePicker.SelectedPlatform = viewModel.GamePicker.Platforms.Single(choice => choice.Value is Platform.GameCube);

        Assert.Equal("Import a GameCube game?", viewModel.Dialog!.Title);
        Assert.Null(viewModel.GamePicker.SelectedPlatform);
    }

    [Fact]
    public async Task SelectedGame_BaseRemoved_MovesToAnotherGameAndThenToNone()
    {
        await StartWithAsync("GGVE78");
        await StartWithAsync("GQPE78");
        BasesViewModel bases = (BasesViewModel)ItemFor(typeof(BasesViewModel)).Page;
        Assert.Equal(Game.Movie, viewModel.GamePicker.SelectedGame!.Value);

        await RemoveAsync("movie");
        Assert.Equal(Game.Bfbb, viewModel.GamePicker.SelectedGame!.Value);

        await RemoveAsync("bfbb");
        Assert.Null(viewModel.GamePicker.SelectedGame);
        Assert.Null(viewModel.GamePicker.SelectedPlatform);

        Task RemoveAsync(string game) => bases.DeleteCommand.ExecuteAsync(bases.Bases!.Single(card => card.Id.StartsWith(game, StringComparison.Ordinal)));
    }

    private async Task StartWithAsync(string discId, MainViewModel? started = null)
    {
        string disc = Path.Combine(folder.FullPath, "game.iso");
        await File.WriteAllBytesAsync(disc, new GameCubeImage(("boot.HIP", [1, 2, 3], 0)).WriteId(discId).ToArray(), TestContext.Current.CancellationToken);
        await repository.ImportAsync(disc, cancellationToken: TestContext.Current.CancellationToken);
        await (started ?? viewModel).StartAsync();
    }
}
