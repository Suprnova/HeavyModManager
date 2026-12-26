namespace HeavyModManager.App.Toasts;

/// <summary>
/// A short message about something that just happened. It closes by itself, so it mustn't be the only place to find something out.
/// </summary>
/// <remarks>
/// Not a record, so that showing the same message twice counts as a new toast.
/// </remarks>
internal sealed class Toast(string text, ToastKind kind)
{
    public string Text { get; } = text;

    public bool IsError { get; } = kind is ToastKind.Error;

    public bool IsSuccess { get; } = kind is ToastKind.Success;

    /// <summary>
    /// Whether it waits for the player to come back when they're in another window.
    /// </summary>
    public bool IsImportant { get; init; } = kind is ToastKind.Error;

    /// <summary>
    /// How long it stays. Errors stay longer, because they say what to do next.
    /// </summary>
    public TimeSpan Duration { get; init; } = TimeSpan.FromSeconds(kind is ToastKind.Error ? 10 : 5);
}

internal enum ToastKind
{
    Info,
    Success,
    Error,
}
