using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using HeavyModManager.App.Toasts;
using System.Diagnostics;

namespace HeavyModManager.App.Tests.Toasts;

public class ToastViewTests
{
    private static readonly TimeSpan duration = TimeSpan.FromMilliseconds(100);

    private readonly Toast toast = new("message", ToastKind.Info) { Duration = duration };
    private readonly ToastView view = new();
    private int closed;

    [AvaloniaFact]
    public async Task Toast_LeftAlone_ClosesByItselfOnce()
    {
        Show();
        view.DataContext = toast;

        await WaitUntilClosedAsync();
        await Task.Delay(duration * 3, TestContext.Current.CancellationToken);

        Assert.Equal(1, closed);
    }

    [AvaloniaFact]
    public async Task Toast_UnderThePointer_StaysUntilItLeaves()
    {
        Window window = Show();
        Point center = view.TranslatePoint(new(view.Bounds.Width / 2, view.Bounds.Height / 2), window)!.Value;
        window.MouseMove(center);
        view.DataContext = toast;

        await Task.Delay(duration * 3, TestContext.Current.CancellationToken);
        Assert.Equal(0, closed);

        window.MouseMove(new(1, 1));
        await WaitUntilClosedAsync();
        Assert.Equal(1, closed);
    }

    [AvaloniaFact]
    public async Task ImportantToast_WhilePaused_StaysUntilResumed()
    {
        Show();
        view.IsPaused = true;
        view.DataContext = new Toast("message", ToastKind.Error) { Duration = duration };

        await Task.Delay(duration * 3, TestContext.Current.CancellationToken);
        Assert.Equal(0, closed);

        view.IsPaused = false;
        await WaitUntilClosedAsync();
        Assert.Equal(1, closed);
    }

    [AvaloniaFact]
    public async Task OtherToast_WhilePaused_ClosesByItself()
    {
        Show();
        view.IsPaused = true;
        view.DataContext = toast;

        await WaitUntilClosedAsync();

        Assert.Equal(1, closed);
    }

    private Window Show()
    {
        Window window = new() { Width = 800, Height = 600, Content = view };
        window.Show();
        view.GetVisualDescendants().OfType<Button>().Single().Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => closed++);
        return window;
    }

    private async Task WaitUntilClosedAsync()
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (closed is 0 && waited.Elapsed < TimeSpan.FromSeconds(10))
            await Task.Delay(10, TestContext.Current.CancellationToken);
    }
}
