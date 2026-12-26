using CommunityToolkit.Mvvm.ComponentModel;

namespace HeavyModManager.App.Shell;

/// <summary>
/// An option in the top bar's drop-downs.
/// </summary>
internal abstract partial class Choice(string name) : ObservableObject
{
    public string Name { get; } = name;

    /// <summary>
    /// Whether the player has no base for it, so it can't be selected.
    /// </summary>
    [ObservableProperty]
    public partial bool IsMissing { get; set; }

    // What screen readers say.
    public override string ToString() => Name;
}

internal sealed class Choice<T>(T value, string name) : Choice(name)
{
    public T Value { get; } = value;
}
