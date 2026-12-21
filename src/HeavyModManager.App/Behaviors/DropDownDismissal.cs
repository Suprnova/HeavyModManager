using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace HeavyModManager.App.Behaviors;

/// <summary>
/// Closes an open <see cref="ComboBox"/> drop-down when the pointer is pressed anywhere else in its window.
/// </summary>
/// <remarks>
/// App.axaml passes pointer input through a drop-down's light-dismiss overlay, so the rest of the window keeps
/// its hover effects while a drop-down is open. The overlay then never sees the press that would close it,
/// so this closes it instead, and the press still reaches whatever was clicked.
/// </remarks>
internal static class DropDownDismissal
{
    private static ComboBox? openComboBox;

    /// <summary>
    /// Starts closing open drop-downs on outside presses in every window of the app.
    /// </summary>
    public static void Enable()
    {
        ComboBox.IsDropDownOpenProperty.Changed.AddClassHandler<ComboBox>(OnIsDropDownOpenChanged);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>(OnPointerPressed, RoutingStrategies.Tunnel);
    }

    private static void OnIsDropDownOpenChanged(ComboBox comboBox, AvaloniaPropertyChangedEventArgs e)
    {
        if (comboBox.IsDropDownOpen)
            openComboBox = comboBox;
        else if (openComboBox == comboBox)
            openComboBox = null;
    }

    private static void OnPointerPressed(TopLevel topLevel, PointerPressedEventArgs e)
    {
        if (openComboBox is { } comboBox && e.Source is Visual source && !IsInside(comboBox, source))
            comboBox.IsDropDownOpen = false;
    }

    // A press on the combo box itself is left to the combo box, which closes the drop-down on its own.
    // The drop-down's list sits outside the combo box's visual tree, in an overlay layer or its own top level.
    private static bool IsInside(ComboBox comboBox, Visual source)
    {
        Control? list = comboBox.GetTemplateDescendants().OfType<Popup>().FirstOrDefault()?.Child;
        return source.GetSelfAndVisualAncestors().Any(visual => visual == comboBox || visual == list);
    }
}
