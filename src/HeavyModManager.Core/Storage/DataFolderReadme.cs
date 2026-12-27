using HeavyModManager.Core.Diagnostics;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// The <c>README.txt</c> that tells players what's in the data folder. One that the player wrote or edited is left alone.
/// </summary>
/// <param name="dataFolder">The data folder.</param>
/// <param name="text">What it says, in the player's language.</param>
/// <param name="staging">Where it's written before it replaces the previous one.</param>
internal sealed class DataFolderReadme(string dataFolder, string text, StagingFolder staging)
{
    private readonly string path = Path.Combine(dataFolder, "README.txt");
    private readonly string contents = text.ReplaceLineEndings();

    public string Text => contents;

    /// <summary>
    /// Updates the file, but doesn't bring back one the player deleted.
    /// </summary>
    public void UpdateExisting()
    {
        if (File.Exists(path))
            Write();
    }

    /// <summary>
    /// Writes the file, or updates it if the app wrote it and the text has changed.
    /// </summary>
    public void Write()
    {
        string stagedPath = staging.GetNewPath();
        try
        {
            // With any other date, the player wrote or edited the file.
            FileInfo file = new(path);
            if (file.Exists && (!ObjectStore.HasAppDate(file) || File.ReadAllText(path) == contents))
                return;

            File.WriteAllText(stagedPath, contents);
            ObjectStore.SetAppDate(stagedPath);
            File.Move(stagedPath, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing depends on it, and the next import or start tries again.
            Log.Warn("Couldn't write README.txt.", exception);
        }
        finally
        {
            StagingFolder.TryDelete(stagedPath);
        }
    }
}
