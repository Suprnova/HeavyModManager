using CommunityToolkit.Mvvm.ComponentModel;

namespace HeavyModManager.App.ViewModels;

/// <summary>
/// A dialog shown over the window. Its subclass's view is the dialog's body.
/// </summary>
internal abstract class DialogViewModel(string title) : ObservableObject
{
    public string Title { get; } = title;
}
