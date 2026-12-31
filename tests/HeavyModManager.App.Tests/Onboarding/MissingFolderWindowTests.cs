using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HeavyModManager.App.Lang;
using HeavyModManager.App.Onboarding;
using HeavyModManager.Core.Settings;

namespace HeavyModManager.App.Tests.Onboarding;

public sealed class MissingFolderWindowTests
{
    [AvaloniaFact]
    public async Task WaitForAsync_Shown_ReplacesTheErrorUntilItEnds()
    {
        MissingFolderViewModel viewModel = Create(_ => { });
        MissingFolderWindow window = new() { DataContext = viewModel };
        TaskCompletionSource<string?> finding = new();
        window.Show();

        Task waiting = viewModel.WaitForAsync(finding.Task);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Strings.MissingFolderLookingTitle, VisibleTexts(window));
        Assert.DoesNotContain(Strings.MissingFolderTitle, VisibleTexts(window));
        Assert.All(window.GetVisualDescendants().OfType<Button>(), button => Assert.False(button.IsEffectivelyEnabled));

        finding.SetResult(null);
        await waiting;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Strings.MissingFolderTitle, VisibleTexts(window));
        Assert.DoesNotContain(Strings.MissingFolderLookingTitle, VisibleTexts(window));
        Assert.All(window.GetVisualDescendants().OfType<Button>(), button => Assert.True(button.IsEffectivelyEnabled));
        window.Close();
    }

    [AvaloniaFact]
    public void WaitForAsync_FoundWhileTheWindowOpens_CanCloseIt()
    {
        MissingFolderWindow window = new();
        MissingFolderViewModel viewModel = Create(_ => window.Close());
        window.DataContext = viewModel;
        window.Opened += async (_, _) => await viewModel.WaitForAsync(Task.FromResult<string?>("found"));

        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.False(window.IsVisible);
    }

    private static MissingFolderViewModel Create(Action<string> finish) => new(new(), new SettingsFile("unused.json"), "missing", finish, () => { });

    private static IEnumerable<string?> VisibleTexts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text);
}
