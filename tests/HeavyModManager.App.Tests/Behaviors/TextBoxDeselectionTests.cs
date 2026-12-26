using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace HeavyModManager.App.Tests.Behaviors;

public sealed class TextBoxDeselectionTests : IDisposable
{
    private readonly TextBox textBox = new() { Text = "text", Width = 200 };
    private readonly Border empty = new() { Width = 200, Height = 200, Background = Brushes.White };
    private readonly Button button = new() { Content = "button" };
    private readonly Window window;

    public TextBoxDeselectionTests()
    {
        window = new() { Width = 400, Height = 400, Content = new StackPanel { Children = { textBox, empty, button } } };
        window.Show();
        textBox.MouseClick();
        Assert.True(textBox.IsFocused);
    }

    public void Dispose() => window.Close();

    [AvaloniaFact]
    public void Press_OnAnEmptyArea_Deselects()
    {
        empty.MouseClick();

        Assert.False(textBox.IsFocused);
    }

    [AvaloniaFact]
    public void Press_OnTheTextBox_KeepsItSelected()
    {
        textBox.MouseClick();

        Assert.True(textBox.IsFocused);
    }

    [AvaloniaFact]
    public void Press_OnAButton_MovesTheFocusThere()
    {
        button.MouseClick();

        Assert.True(button.IsFocused);
    }

    [AvaloniaFact]
    public void Press_InTheTextBoxsMenu_ActsOnTheSelectedText()
    {
        textBox.SelectAll();
        textBox.ContextFlyout!.ShowAt(textBox);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        MenuFlyoutPresenter menu = TopLevel.GetTopLevel(textBox)!.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single();

        menu.GetVisualDescendants().OfType<MenuItem>().First().MouseClick();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("", textBox.Text ?? "");
    }
}
