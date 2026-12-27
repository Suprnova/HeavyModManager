using HeavyModManager.Core.Diagnostics;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// The folder where files are written before they're moved into place, so that a crash never leaves an incomplete one there.
/// </summary>
/// <param name="dataFolder">The data folder that holds it.</param>
internal sealed class StagingFolder(string dataFolder)
{
    // Tells HMM's files from any others, in case the player chose a data folder that already had a folder with this name.
    private const string Extension = ".hmm-staged";

    private readonly string path = Path.Combine(dataFolder, "tmp");

    /// <summary>
    /// Creates the folder if necessary, and returns an unused path in it.
    /// </summary>
    public string GetNewPath()
    {
        Directory.CreateDirectory(path);
        return Path.Combine(path, $"{Guid.NewGuid():N}{Extension}");
    }

    /// <summary>
    /// Deletes the files that crashed operations left behind. Only safe while holding the <see cref="DataFolderLock"/>.
    /// </summary>
    public void Clear()
    {
        if (!Directory.Exists(path))
            return;

        foreach (string file in Directory.GetFiles(path, $"*{Extension}"))
            TryDelete(file);
    }

    /// <summary>
    /// Checks whether the data folder's drive has hard links, by making one.
    /// </summary>
    public bool SupportsHardLinks()
    {
        string target = GetNewPath();
        string link = GetNewPath();
        try
        {
            File.WriteAllBytes(target, []);
            new FileInfo(link).CreateAsHardLink(target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn("The data folder's drive has no hard links.", exception);
            return false;
        }
        finally
        {
            TryDelete(link);
            TryDelete(target);
        }
    }

    /// <summary>
    /// Deletes a file, or leaves it for the next cleanup if another program is using it.
    /// </summary>
    public static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't delete \"{file}\".", exception);
        }
    }
}
