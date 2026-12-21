namespace HeavyModManager.App;

/// <summary>
/// Reads files the build embeds in the assembly.
/// </summary>
internal static class EmbeddedResource
{
    /// <summary>
    /// Opens the embedded resource with the logical name <paramref name="name"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The assembly has no resource named <paramref name="name"/>.</exception>
    public static Stream Open(string name) =>
        typeof(EmbeddedResource).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"No embedded resource named {name}.");

    /// <summary>
    /// Reads the embedded resource with the logical name <paramref name="name"/> as UTF-8 text.
    /// </summary>
    /// <exception cref="InvalidOperationException">The assembly has no resource named <paramref name="name"/>.</exception>
    public static string ReadText(string name)
    {
        using StreamReader reader = new(Open(name));
        return reader.ReadToEnd();
    }
}
