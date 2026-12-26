using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace HeavyModManager.App.Dialogs;

internal sealed partial class DialogView : UserControl
{
    private IInputElement? returnFocus;

    public DialogView() => InitializeComponent();

    // Focus moves into the dialog when it opens, and back to what had it when it closes.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not null)
        {
            returnFocus ??= TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            Dispatcher.UIThread.Post(() => CloseButton.Focus());
        }
        else
        {
            returnFocus?.Focus();
            returnFocus = null;
        }
    }
}
