using System.Buffers;
using System.Text;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// Checks paths that come from discs and mods before they're used as file names.
/// </summary>
/// <remarks>
/// The rules are the same on every platform, so a path accepted on one can be stored on all of them.
/// </remarks>
public static class PortablePath
{
    private const int MaxNameBytes = 255;

    private static readonly SearchValues<char> forbiddenCharacters =
        SearchValues.Create([.. Enumerable.Range(0, ' ').Select(static code => (char)code), .. "<>:\"\\|?*"]);

    /// <summary>
    /// Checks that a path is relative, stays inside the folder it's resolved against, and can be stored on Windows, macOS and Linux.
    /// </summary>
    /// <param name="path">The path to check, with <c>/</c> between its names.</param>
    /// <returns><see langword="true"/> if the path is safe to use; otherwise, <see langword="false"/>.</returns>
    public static bool IsValid(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        return path.Split('/').All(IsValidName);
    }

    // Names ending in a dot include "." and "..".
    private static bool IsValidName(string name) =>
        name is not ("" or [.., '.' or ' '])
        && !name.ContainsAny(forbiddenCharacters)
        && !name.EnumerateRunes().Contains(Rune.ReplacementChar)
        && Encoding.UTF8.GetByteCount(name) <= MaxNameBytes
        && !IsDeviceName(name);

    // Windows reserves these names with any extension, and ignores spaces before it.
    private static bool IsDeviceName(string name) =>
        name.Split('.')[0].TrimEnd(' ').ToUpperInvariant()
            is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            or ['C', 'O', 'M', (>= '0' and <= '9') or '¹' or '²' or '³']
            or ['L', 'P', 'T', (>= '0' and <= '9') or '¹' or '²' or '³'];
}
