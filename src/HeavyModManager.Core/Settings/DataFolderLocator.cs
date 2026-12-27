using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Settings;

/// <summary>
/// Finds the data folder, and suggests where to put a new one.
/// </summary>
public sealed class DataFolderLocator
{
    private const string AppName = "HeavyModManager";

    private static readonly string[] oneDriveVariables = ["OneDrive", "OneDriveConsumer", "OneDriveCommercial"];

    private readonly string? appFolder;
    private readonly string localFolder;
    private readonly IReadOnlyList<string> syncedFolders;

    /// <summary>
    /// Creates a locator for the running app.
    /// </summary>
    public DataFolderLocator()
        : this(
            // Elsewhere the app can be in a read-only image, or in a signed bundle that writing to would break.
            OperatingSystem.IsWindows() ? AppContext.BaseDirectory : null,
            LocalFolder,
            [.. oneDriveVariables.Select(Environment.GetEnvironmentVariable).OfType<string>().Where(Path.IsPathFullyQualified)])
    {
    }

    internal DataFolderLocator(string? appFolder, string localFolder, IReadOnlyList<string> syncedFolders)
    {
        this.appFolder = appFolder;
        this.localFolder = localFolder;
        this.syncedFolders = syncedFolders;
    }

    /// <summary>
    /// The app's folder in the user's local app data folder.
    /// </summary>
    internal static string LocalFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        AppName);

    /// <summary>
    /// Finds the data folder that the app has been using.
    /// </summary>
    /// <param name="saved">The path in the settings.</param>
    /// <returns>
    /// The saved folder if it exists. Otherwise the default one if it has been used, as when the player moved the app together with its data.
    /// <see langword="null"/> if neither can be found.
    /// </returns>
    public string? Find(string? saved)
    {
        if (saved is not null && Path.IsPathFullyQualified(saved) && Directory.Exists(saved))
            return saved;

        string suggested = Suggest().Path;
        return DataFolderLock.HasBeenUsed(suggested) ? suggested : null;
    }

    /// <summary>
    /// Suggests a place for a new data folder: next to the app on Windows, so that deleting the app's folder deletes everything,
    /// or the user's local app data folder if that isn't possible.
    /// </summary>
    /// <returns>The place, and what's wrong with the folder next to the app if that isn't it.</returns>
    public DataFolderSuggestion Suggest()
    {
        if (appFolder is null)
            return new(localFolder, null);

        string preferred = GetAppData(appFolder);
        return Check(preferred) is { } problem ? new(localFolder, problem) : new(preferred, null);
    }

    /// <summary>
    /// Turns the folder that the player chose into a data folder. The app's files are never mixed with others,
    /// so this is a new folder inside the chosen one if that already has something in it. The places that <see cref="Suggest"/> returns stay the same when they're chosen.
    /// </summary>
    /// <param name="chosen">The full path of the chosen folder.</param>
    /// <returns>The full path of the data folder.</returns>
    /// <exception cref="IOException">The chosen folder can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The chosen folder isn't accessible.</exception>
    public string Resolve(string chosen)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosen));
        if (appFolder is not null && IsSame(path, appFolder))
            return GetAppData(appFolder);

        // It can already hold the settings file.
        if (IsSame(path, localFolder))
            return localFolder;

        bool isFree = Path.GetPathRoot(path) != path && (!Directory.Exists(path) || !Directory.EnumerateFileSystemEntries(path).Any());
        return isFree || DataFolderLock.HasBeenUsed(path) ? path : Path.Combine(path, AppName);
    }

    /// <summary>
    /// Checks whether a folder is a data folder that has been used.
    /// </summary>
    /// <param name="path">The full path of the folder.</param>
    /// <returns><see langword="true"/> if it is, or <see langword="false"/> if it's another folder or can't be found.</returns>
    public static bool IsDataFolder(string path) => DataFolderLock.HasBeenUsed(path);

    /// <summary>
    /// Checks whether a folder is a good place for the data folder.
    /// </summary>
    /// <param name="path">The full path of the folder, which doesn't have to exist yet.</param>
    /// <returns>What's wrong with it, or <see langword="null"/> if nothing is.</returns>
    public DataFolderProblem? Check(string path) =>
        !IsWritable(path) ? DataFolderProblem.NotWritable
        : syncedFolders.Any(synced => IsInside(path, synced)) ? DataFolderProblem.Synced
        : null;

    private static string GetAppData(string appFolder) => Path.Combine(appFolder, "data");

    private static bool IsSame(string path, string other) => Path.GetRelativePath(other, path) == ".";

    // Makes a folder rather than a file, because a user can often do only that at the top of a drive.
    private static bool IsWritable(string path)
    {
        string? existing = path;
        while (existing is not null && !Directory.Exists(existing))
            existing = Path.GetDirectoryName(existing);

        if (existing is null)
            return false;

        string probe = Path.Combine(existing, $".hmm-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(probe);
            Directory.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"\"{path}\" isn't writable.", exception);
            return false;
        }
    }

    private static bool IsInside(string path, string folder)
    {
        string relative = Path.GetRelativePath(folder, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
    }
}

/// <summary>
/// A place for a new data folder.
/// </summary>
/// <param name="Path">The full path of the folder.</param>
/// <param name="AppFolderProblem">Why it isn't next to the app, or <see langword="null"/> if it is or there is no need to explain.</param>
public sealed record DataFolderSuggestion(string Path, DataFolderProblem? AppFolderProblem);

/// <summary>
/// Why a folder isn't a good place for the data folder.
/// </summary>
public enum DataFolderProblem
{
    /// <summary>The app can't make files there, or the drive isn't connected.</summary>
    NotWritable,

    /// <summary>OneDrive syncs it, so it would upload gigabytes of game files.</summary>
    Synced,
}
