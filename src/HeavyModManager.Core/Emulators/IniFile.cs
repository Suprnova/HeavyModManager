using HeavyModManager.Core.Diagnostics;

namespace HeavyModManager.Core.Emulators;

/// <summary>
/// Minimal case-insensitive reader for INI files.
/// </summary>
internal sealed class IniFile
{
    private readonly Dictionary<string, Dictionary<string, string>> sections;

    private IniFile(Dictionary<string, Dictionary<string, string>> sections) => this.sections = sections;

    /// <summary>
    /// Gets the value for a key in a section, or <see langword="null"/> if absent.
    /// </summary>
    public string? Get(string section, string key) =>
        sections.TryGetValue(section, out Dictionary<string, string>? values) && values.TryGetValue(key, out string? value)
            ? value
            : null;

    /// <summary>
    /// Checks whether a key exists in a section.
    /// </summary>
    public bool Contains(string section, string key) =>
        sections.TryGetValue(section, out Dictionary<string, string>? values) && values.ContainsKey(key);

    /// <summary>
    /// Reads an INI file, returning an empty instance if it's missing or can't be read. Never logs the file's contents.
    /// </summary>
    public static IniFile Read(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new([with(StringComparer.OrdinalIgnoreCase)]);

            return Parse(File.ReadLines(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't read INI file \"{path}\".", exception);
            return new([with(StringComparer.OrdinalIgnoreCase)]);
        }
    }

    internal static IniFile Parse(IEnumerable<string> lines)
    {
        Dictionary<string, Dictionary<string, string>> sections = [with(StringComparer.OrdinalIgnoreCase)];
        Dictionary<string, string>? current = null;

        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length is 0 || line[0] is ';' or '#')
                continue;

            if (line[0] is '[' && line.IndexOf(']', StringComparison.Ordinal) is > 0 and int end)
            {
                string name = line[1..end].Trim();
                if (!sections.TryGetValue(name, out current))
                {
                    current = [with(StringComparer.OrdinalIgnoreCase)];
                    sections[name] = current;
                }

                continue;
            }

            if (current is null)
                continue;

            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
                continue;

            string key = line[..equals].Trim();
            string value = line[(equals + 1)..].Trim();
            current[key] = value;
        }

        return new(sections);
    }
}
