using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace HeavyModManager.App.Views;

internal sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        if (Screens.ScreenFromWindow(this) is not { } screen || FrameSize is not { } frame)
            return;

        Size workingArea = screen.WorkingArea.Size.ToSize(screen.Scaling);
        if (frame.Width > workingArea.Width || frame.Height > workingArea.Height)
            Dispatcher.UIThread.Post(() => WindowState = WindowState.Maximized);
    }
}
