using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace HeavyModManager.App.Tests;

/// <summary>
/// Simulates the mouse over the middle of a control, in whichever top level holds it.
/// </summary>
internal static class PointerInput
{
    public static void MouseClick(this Control control)
    {
        (TopLevel topLevel, Point point) = Locate(control);
        topLevel.MouseDown(point, MouseButton.Left);
        topLevel.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    public static void MouseHover(this Control control)
    {
        (TopLevel topLevel, Point point) = Locate(control);
        topLevel.MouseMove(point);
        Dispatcher.UIThread.RunJobs();
    }

    public static void MouseScroll(this Control control, double notches, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        (TopLevel topLevel, Point point) = Locate(control);
        topLevel.MouseWheel(point, new Vector(0, notches), modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static (TopLevel TopLevel, Point Point) Locate(Control control)
    {
        TopLevel topLevel = TopLevel.GetTopLevel(control)
            ?? throw new InvalidOperationException($"The {control.GetType().Name} isn't in a window.");
        Point middle = new(control.Bounds.Width / 2, control.Bounds.Height / 2);
        return (topLevel, control.TranslatePoint(middle, topLevel)
            ?? throw new InvalidOperationException($"The {control.GetType().Name} isn't laid out."));
    }
}
