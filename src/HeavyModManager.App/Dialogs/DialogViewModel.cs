using CommunityToolkit.Mvvm.ComponentModel;
using HeavyModManager.App.Lang;

namespace HeavyModManager.App.Dialogs;

/// <summary>
/// A dialog shown over the window. Its subclass's view is the dialog's body.
/// </summary>
/// <param name="title">The dialog's heading.</param>
/// <param name="confirmLabel">What the button that confirms the dialog says, or <see langword="null"/> if the dialog can only be closed.</param>
/// <param name="confirm">Called after the dialog is confirmed and closed.</param>
internal abstract class DialogViewModel(string title, string? confirmLabel = null, Action? confirm = null) : ObservableObject
{
    public string Title { get; } = title;

    public string? ConfirmLabel { get; } = confirmLabel;

    /// <summary>
    /// What the button that closes the dialog without confirming it says.
    /// </summary>
    public virtual string CloseLabel => Strings.DialogCancel;

    /// <summary>
    /// A web page that helps, or <see langword="null"/> if there's none. Opening it leaves the dialog open.
    /// </summary>
    public DialogLink? Link { get; init; }

    /// <summary>
    /// Whether the player can close the dialog. One that can't be closed has its own way to end.
    /// </summary>
    public virtual bool CanClose => true;

    /// <summary>
    /// Whether the dialog can be confirmed as it is now.
    /// </summary>
    public virtual bool CanConfirm => true;

    public virtual void Confirm() => confirm?.Invoke();
}

/// <summary>
/// A button in a dialog that opens a web page.
/// </summary>
internal sealed record DialogLink(string Label, Uri Uri);
