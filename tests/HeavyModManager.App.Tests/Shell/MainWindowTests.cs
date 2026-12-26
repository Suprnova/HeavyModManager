using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HeavyModManager.App.Shell;
using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Tests;
using HeavyModManager.Core.Tests.Discs;

namespace HeavyModManager.App.Tests.Shell;

public sealed class MainWindowTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [AvaloniaFact]
    public async Task GamePicker_GameWithoutABase_KeepsShowingTheSelectedOne()
    {
        string dataFolder = Path.Combine(folder.FullPath, "data");
        string disc = Path.Combine(folder.FullPath, "game.iso");
        await File.WriteAllBytesAsync(disc, new GameCubeImage(("boot.HIP", [1, 2, 3], 0)).ToArray(), TestContext.Current.CancellationToken);
        BaseRepository repository = new(dataFolder, "about this folder", DisplayNames.GetDefaultName);
        await repository.ImportAsync(disc, cancellationToken: TestContext.Current.CancellationToken);
        MainViewModel viewModel = new(repository, dataFolder);
        MainWindow window = new() { DataContext = viewModel };
        window.Show();
        await viewModel.StartAsync();
        ComboBox picker = window.GetVisualDescendants().OfType<ComboBox>().First();
        picker.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();

        picker.ContainerFromItem(viewModel.GamePicker.Games.First(choice => choice.IsMissing))!.MouseClick();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(viewModel.Dialog);
        Assert.Same(viewModel.GamePicker.SelectedGame, picker.SelectedItem);
        Assert.Equal(Game.Bfbb, viewModel.GamePicker.SelectedGame.Value);
        window.Close();
    }
}
