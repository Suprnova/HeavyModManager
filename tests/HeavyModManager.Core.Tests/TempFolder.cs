namespace HeavyModManager.Core.Tests;

/// <summary>
/// A new, empty folder that is deleted at the end of a test.
/// </summary>
internal sealed class TempFolder : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("hmm-tests-");

    public string FullPath => folder.FullName;

    public void Dispose() => folder.Delete(recursive: true);
}
