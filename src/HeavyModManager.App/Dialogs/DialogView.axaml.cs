using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
            Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Input);
        }
        else
        {
            returnFocus?.Focus();
            returnFocus = null;
        }
    }

    private void FocusFirst()
    {
        if (this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } input)
        {
            input.Focus();
            input.SelectAll();
        }
        else
        {
            this.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.IsEffectivelyVisible)?.Focus();
        }
    }
}
