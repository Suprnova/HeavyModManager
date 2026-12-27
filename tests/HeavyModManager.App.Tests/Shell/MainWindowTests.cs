using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HeavyModManager.App.Bases;
using HeavyModManager.App.Emulators;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Settings;
using HeavyModManager.App.Shell;
using HeavyModManager.App.Toasts;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using HeavyModManager.Core.Tests;
using HeavyModManager.Core.Tests.Discs.GameCube;

namespace HeavyModManager.App.Tests.Shell;

public sealed class MainWindowTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [AvaloniaFact]
    public async Task GamePicker_GameWithoutABase_KeepsShowingTheSelectedOne()
    {
        (MainWindow window, MainViewModel viewModel) = await ShowWithABaseAsync();
        ComboBox picker = window.GetVisualDescendants().OfType<ComboBox>().First();
        picker.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();

        picker.ContainerFromItem(viewModel.GamePicker.Games.First(choice => choice.IsMissing))!.MouseClick();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(viewModel.Dialog);
        Assert.Same(viewModel.GamePicker.SelectedGame, picker.SelectedItem);
        Assert.Equal(Game.Bfbb, viewModel.GamePicker.SelectedGame!.Value);
        window.Close();
    }

    [AvaloniaFact]
    public async Task GamePicker_BaseRemoved_IsEmptyAndOffersTheSameGameEveryTime()
    {
        (MainWindow window, MainViewModel viewModel) = await ShowWithABaseAsync();
        BasesViewModel bases = (BasesViewModel)viewModel.SecondaryItems[0].Page;
        ComboBox picker = window.GetVisualDescendants().OfType<ComboBox>().First();
        Assert.Same(viewModel.GamePicker.SelectedGame, picker.SelectedItem);

        await bases.DeleteCommand.ExecuteAsync(bases.Bases![0]);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(picker.SelectedItem);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            picker.ContainerFromItem(viewModel.GamePicker.Games.Single(choice => choice.Value is Game.Bfbb))!.MouseClick();
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(viewModel.Dialog);
            Assert.Null(picker.SelectedItem);
            viewModel.CloseDialogCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
        }

        window.Close();
    }

    [AvaloniaFact]
    public async Task PlayButton_DolphinNeverChosen_OpensADialogWithADownloadLink()
    {
        (MainWindow window, MainViewModel viewModel) = await ShowWithABaseAsync();
        Dispatcher.UIThread.RunJobs();

        window.GetVisualDescendants().OfType<Button>().Single(button => Strings.HomePlay.Equals(button.Content)).MouseClick();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Strings.WhereIsDolphinTitle, viewModel.Dialog!.Title);
        HyperlinkButton link = window.GetVisualDescendants().OfType<HyperlinkButton>().Single(button => button.IsEffectivelyVisible);
        Assert.Equal("dolphin-emu.org", link.NavigateUri!.Host);
        window.Close();
    }

    [AvaloniaFact]
    public async Task DolphinWindowChoice_Clicked_ChangesTheSetting()
    {
        (MainWindow window, MainViewModel viewModel) = await ShowWithABaseAsync();
        NavItem item = viewModel.SecondaryItems.Single(item => item.Page is SettingsViewModel);
        DolphinLocation dolphin = ((SettingsViewModel)item.Page).Dolphin;
        viewModel.NavigateCommand.Execute(item);
        Dispatcher.UIThread.RunJobs();
        RadioButton[] choices = [.. window.GetVisualDescendants().OfType<RadioButton>()];
        Assert.Equal([true, false], choices.Select(choice => choice.IsChecked));

        choices[1].MouseClick();
        Dispatcher.UIThread.RunJobs();
        Assert.True(dolphin.ShowsMainWindow);

        choices[0].MouseClick();
        Dispatcher.UIThread.RunJobs();
        Assert.False(dolphin.ShowsMainWindow);
        window.Close();
    }

    [AvaloniaFact]
    public async Task BaseMenu_Rename_OpensItsDialog()
    {
        (MainWindow window, MainViewModel viewModel) = await ShowWithABaseAsync();

        ClickInMenu(window, viewModel, Strings.BasesRename);

        Assert.IsType<RenameViewModel>(viewModel.Dialog);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Verify_JustStarted_MovesNothingUntilItsCardShows()
    {
        (MainWindow window, MainViewModel viewModel) = await ShowWithABaseAsync();
        BasesViewModel bases = (BasesViewModel)viewModel.SecondaryItems[0].Page;
        viewModel.NavigateCommand.Execute(viewModel.SecondaryItems[0]);
        double before = GetCardTop();
        Task verify;
        using (await DataFolderLock.AcquireAsync(bases.DataFolder, TestContext.Current.CancellationToken))
        {
            verify = bases.VerifyAsync(bases.Bases![0]);
            Assert.Equal(before, GetCardTop());

            await WaitForAsync(() => bases.IsBusy);
            Assert.True(GetCardTop() > before);
        }

        await verify;
        Assert.Equal(before, GetCardTop());
        window.Close();

        double GetCardTop()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Button more = window.GetVisualDescendants().OfType<Button>().Single(button => button.Flyout is not null && button.IsEffectivelyVisible);
            return more.TranslatePoint(default, window)!.Value.Y;
        }
    }

    [AvaloniaFact]
    public async Task Toast_WindowLosesFocus_IsPaused()
    {
        (MainWindow window, _) = await ShowWithABaseAsync();
        ToastView view = window.GetVisualDescendants().OfType<ToastView>().Single();
        Dispatcher.UIThread.RunJobs();
        Assert.False(view.IsPaused);

        window.Hide();
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.IsPaused);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Rename_TypedNameAndEnter_RenamesTheBase()
    {
        (MainWindow window, MainViewModel viewModel) = await ShowWithABaseAsync();
        BasesViewModel bases = (BasesViewModel)viewModel.SecondaryItems[0].Page;
        bases.RenameCommand.Execute(bases.Bases![0]);
        Dispatcher.UIThread.RunJobs();

        window.KeyTextInput("My Game");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await WaitForAsync(() => bases.Bases![0].Name == "My Game");

        Assert.Null(viewModel.Dialog);
        window.Close();
    }

    private static void ClickInMenu(MainWindow window, MainViewModel viewModel, string label)
    {
        viewModel.NavigateCommand.Execute(viewModel.SecondaryItems[0]);
        Dispatcher.UIThread.RunJobs();
        Button more = window.GetVisualDescendants().OfType<Button>().Single(button => button.Flyout is not null && button.IsEffectivelyVisible);
        more.MouseClick();
        MenuFlyout menu = Assert.IsType<MenuFlyout>(more.Flyout);
        menu.Items.OfType<MenuItem>().Single(item => label.Equals(item.Header)).MouseClick();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<(MainWindow Window, MainViewModel ViewModel)> ShowWithABaseAsync()
    {
        string dataFolder = Path.Combine(folder.FullPath, "data");
        string disc = Path.Combine(folder.FullPath, "game.iso");
        await File.WriteAllBytesAsync(disc, new GameCubeImage(("boot.HIP", [1, 2, 3], 0)).ToArray(), TestContext.Current.CancellationToken);
        BaseRepository repository = new(dataFolder, "about this folder", DisplayNames.GetDefaultName);
        await repository.ImportAsync(disc, cancellationToken: TestContext.Current.CancellationToken);
        MainViewModel viewModel = new(repository, dataFolder, new(), new(Path.Combine(folder.FullPath, "settings.json")), (_, _) => { }, () => Task.FromResult<string?>(null));
        MainWindow window = new() { DataContext = viewModel };
        window.Show();
        await viewModel.StartAsync();
        return (window, viewModel);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition())
            await Task.Delay(10, timeout.Token);
    }
}
