using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Threading;

namespace HeavyModManager.App.Shell;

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

    // The view model can refuse a choice. The binding doesn't notice, because the property never changed.
    private void ShowAcceptedChoice(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox picker)
            Dispatcher.UIThread.Post(() => BindingOperations.GetBindingExpressionBase(picker, SelectingItemsControl.SelectedItemProperty)?.UpdateTarget());
    }
}
