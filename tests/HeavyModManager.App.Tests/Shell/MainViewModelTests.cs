using HeavyModManager.App.Bases;
using HeavyModManager.App.Creator;
using HeavyModManager.App.Home;
using HeavyModManager.App.Library;
using HeavyModManager.App.Settings;
using HeavyModManager.App.Shell;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Games;

namespace HeavyModManager.App.Tests.Shell;

public class MainViewModelTests
{
    private readonly MainViewModel viewModel = new();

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
    public void Navigate_WithAToast_ClosesIt()
    {
        viewModel.ShowToast(new("message", ToastKind.Info));
        Assert.True(viewModel.IsToastOpen);

        viewModel.NavigateCommand.Execute(ItemFor(typeof(LibraryViewModel)));

        Assert.False(viewModel.IsToastOpen);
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
}
