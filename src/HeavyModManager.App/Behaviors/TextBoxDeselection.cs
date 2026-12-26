using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace HeavyModManager.App.Behaviors;

/// <summary>
/// Takes the focus off a <see cref="TextBox"/> when the pointer is pressed anywhere else in its window.
/// </summary>
/// <remarks>
/// Avalonia only moves the focus when the press lands on something that can have it, so a press on an empty area would leave the caret blinking.
/// </remarks>
internal static class TextBoxDeselection
{
    /// <summary>
    /// Starts deselecting text boxes on outside presses in every window of the app.
    /// </summary>
    public static void Enable() =>
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>(OnPointerPressed, RoutingStrategies.Tunnel);

    private static void OnPointerPressed(TopLevel topLevel, PointerPressedEventArgs e)
    {
        if (topLevel.FocusManager is { } focus
            && focus.GetFocusedElement() is TextBox textBox
            && e.Source is Visual source
            && !source.GetSelfAndVisualAncestors().Contains(textBox))
        {
            focus.Focus(null);
        }
    }
}
