namespace HeavyModManager.App.Dialogs;

/// <summary>
/// A dialog that says something, and can ask the player to confirm it.
/// </summary>
internal sealed class MessageViewModel(string title, string message, string? confirmLabel = null, Action? confirm = null)
    : DialogViewModel(title, confirmLabel, confirm)
{
    public string Message { get; } = message;
}
