using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;

namespace HeavyModManager.App.Tests.Behaviors;

public sealed class DropDownDismissalTests : IDisposable
{
    private readonly ComboBox comboBox;
    private readonly Button button;
    private readonly Window window;
    private int clicks;

    public DropDownDismissalTests()
    {
        comboBox = new ComboBox { ItemsSource = new[] { "Vanilla", "Deluxe", "BFBB 2.0" }, SelectedIndex = 0 };
        button = new Button { Content = "Elsewhere" };
        button.Click += (_, _) => clicks++;

        // side by side, so the open drop-down doesn't cover the button
        window = new Window
        {
            Width = 600,
            Height = 400,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 40, Children = { comboBox, button } },
        };
        window.Show();
        comboBox.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose() => window.Close();

    [AvaloniaFact]
    public void PointerPress_OutsideOpenDropDown_ClosesDropDown()
    {
        button.MouseClick();

        Assert.False(comboBox.IsDropDownOpen);
    }

    [AvaloniaFact]
    public void PointerPress_OutsideOpenDropDown_ReachesPressedControl()
    {
        button.MouseClick();

        Assert.Equal(1, clicks);
    }

    [AvaloniaFact]
    public void PointerPress_OnOpenComboBox_ClosesDropDown()
    {
        comboBox.MouseClick();

        Assert.False(comboBox.IsDropDownOpen);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    public void PointerPress_OnDropDownItem_SelectsItem(int index)
    {
        var item = Assert.IsType<ComboBoxItem>(comboBox.ContainerFromIndex(index));

        item.MouseClick();

        Assert.Equal(index, comboBox.SelectedIndex);
    }

    [AvaloniaFact]
    public void PointerMove_OverControlWhileDropDownOpen_SetsPointerOver()
    {
        button.MouseHover();

        Assert.True(button.IsPointerOver);
    }
}
