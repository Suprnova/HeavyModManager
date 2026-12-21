using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using System.Diagnostics;

namespace HeavyModManager.App.Tests.Behaviors;

public sealed class SmoothScrollingTests : IDisposable
{
    // ScrollViewer's own distance per wheel notch, which SmoothScrolling keeps.
    private const double NotchDistance = 50;

    private readonly ScrollViewer viewer;
    private readonly Window window;

    public SmoothScrollingTests()
    {
        viewer = new ScrollViewer { Content = new Border { Height = 2000 } };
        window = new Window { Width = 400, Height = 300, Content = viewer };
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose() => window.Close();

    // Frames carry the real time, so easing only settles once enough of it has passed.
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);

    private static void RunFrame()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void RunFramesUntilSettled()
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < SettleTime)
        {
            RunFrame();
            Thread.Sleep(TimeSpan.FromMilliseconds(16));
        }
    }

    [AvaloniaFact]
    public void Wheel_OneNotch_MovesPartWayOnFirstFrame()
    {
        viewer.MouseScroll(-1);

        RunFrame();

        Assert.True(viewer.Offset.Y is > 0 and < NotchDistance, $"Offset {viewer.Offset.Y} isn't part-way to {NotchDistance}.");
    }

    [AvaloniaFact]
    public void Wheel_OneNotch_SettlesOneNotchAway()
    {
        viewer.MouseScroll(-1);

        RunFramesUntilSettled();

        Assert.Equal(NotchDistance, viewer.Offset.Y);
    }

    [AvaloniaTheory]
    [InlineData(-2)]
    [InlineData(-5)]
    public void Wheel_SeveralNotchesAtOnce_SettlesThatManyNotchesAway(int notches)
    {
        viewer.MouseScroll(notches);

        RunFramesUntilSettled();

        Assert.Equal(-notches * NotchDistance, viewer.Offset.Y);
    }

    [AvaloniaFact]
    public void Wheel_AnotherNotchWhileEasing_AddsToTarget()
    {
        viewer.MouseScroll(-1);
        RunFrame();

        viewer.MouseScroll(-1);
        RunFramesUntilSettled();

        Assert.Equal(2 * NotchDistance, viewer.Offset.Y);
    }

    [AvaloniaFact]
    public void Wheel_PastEnd_StopsAtEnd()
    {
        double end = viewer.Extent.Height - viewer.Viewport.Height;
        viewer.Offset = new Vector(0, end - NotchDistance / 2);

        viewer.MouseScroll(-1);
        RunFramesUntilSettled();

        Assert.Equal(end, viewer.Offset.Y);
    }

    [AvaloniaFact]
    public void Frame_AfterOffsetMovedElsewhere_LeavesOffsetThere()
    {
        viewer.MouseScroll(-3);
        RunFrame();

        viewer.Offset = new Vector(0, 10);
        RunFramesUntilSettled();

        Assert.Equal(10, viewer.Offset.Y);
    }

    [AvaloniaTheory]
    [InlineData(-0.5)]
    [InlineData(-1.25)]
    public void Wheel_FractionalNotch_JumpsWithoutEasing(double notches)
    {
        viewer.MouseScroll(notches);

        Assert.Equal(-notches * NotchDistance, viewer.Offset.Y);
    }

    [AvaloniaTheory]
    [InlineData(RawInputModifiers.Control)]
    [InlineData(RawInputModifiers.Alt)]
    public void Wheel_WithModifierKey_JumpsWithoutEasing(RawInputModifiers modifiers)
    {
        viewer.MouseScroll(-1, modifiers);

        Assert.Equal(NotchDistance, viewer.Offset.Y);
    }

    [AvaloniaFact]
    public void Wheel_InnerViewerAtEnd_EasesOuterViewer()
    {
        ScrollViewer inner = new() { Height = 100, Content = new Border { Height = 200 } };
        viewer.Content = new StackPanel { Children = { inner, new Border { Height = 2000 } } };
        Dispatcher.UIThread.RunJobs();
        inner.Offset = new Vector(0, 100);

        inner.MouseScroll(-1);
        RunFramesUntilSettled();

        Assert.Equal(NotchDistance, viewer.Offset.Y);
    }
}
