using HeavyModManager.Core.Diagnostics;
using System.Text.Json;

namespace HeavyModManager.Core.Settings;

/// <summary>
/// The file that holds the <see cref="AppSettings"/>.
/// </summary>
/// <param name="path">The path of the file, which doesn't have to exist yet.</param>
public sealed class SettingsFile(string path)
{
    /// <summary>
    /// Creates the file at its usual place, in the user's local app data folder. It stays there wherever the app and the data folder are.
    /// </summary>
    /// <returns>The file.</returns>
    public static SettingsFile CreateDefault() => new(Path.Combine(DataFolderLocator.LocalFolder, "settings.json"));

    /// <summary>
    /// Reads the settings.
    /// </summary>
    /// <returns>The settings, or the defaults if the file is missing, damaged or can't be read.</returns>
    public AppSettings Load()
    {
        if (!File.Exists(path))
            return new();

        try
        {
            using FileStream file = File.OpenRead(path);
            return JsonSerializer.Deserialize(file, SettingsJsonContext.Default.AppSettings) ?? new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn("Couldn't read the settings, so the defaults are used.", exception);
            return new();
        }
    }

    /// <summary>
    /// Replaces the settings. If this fails, the file keeps the previous ones.
    /// </summary>
    /// <param name="settings">The new settings.</param>
    /// <exception cref="IOException">The file can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file or its folder isn't writable.</exception>
    public void Save(AppSettings settings)
    {
        string stagedPath = $"{path}.new";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using (FileStream staged = File.Create(stagedPath))
        {
            JsonSerializer.Serialize(staged, settings, SettingsJsonContext.Default.AppSettings);
            staged.Flush(flushToDisk: true);
        }

        File.Move(stagedPath, path, overwrite: true);
    }
}
