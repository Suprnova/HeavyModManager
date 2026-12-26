namespace HeavyModManager.App.Shell;

/// <summary>
/// An option in the top bar's drop-downs.
/// </summary>
internal abstract class Choice(string name)
{
    public string Name { get; } = name;

    // What screen readers say.
    public override string ToString() => Name;
}

internal sealed class Choice<T>(T value, string name) : Choice(name)
{
    public T Value { get; } = value;
}
