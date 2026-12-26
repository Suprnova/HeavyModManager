namespace HeavyModManager.Core.Storage;

/// <summary>
/// Keeps the player's files from a linked folder, at the same paths. A file whose path is taken gets a number, such as <c>in2 (2).ini</c>.
/// </summary>
/// <param name="path">The path of the folder, which is created only once there's something to keep.</param>
internal sealed class RecoveredFolder(string path)
{
    /// <summary>
    /// Moves a file or folder here.
    /// </summary>
    /// <param name="source">The path of the file or folder.</param>
    /// <param name="name">Its path within the linked folder.</param>
    /// <returns>Where it is now.</returns>
    public string Add(string source, string name) => Move(source, Path.GetFullPath(Path.Combine(path, name)));

    /// <summary>
    /// Moves everything in a linked folder here, and deletes the folder.
    /// </summary>
    /// <param name="source">The path of the linked folder.</param>
    public void AddAll(string source) => Merge(new DirectoryInfo(source), path);

    private static void Merge(FileSystemInfo source, string destination)
    {
        if (source is DirectoryInfo { LinkTarget: null } folder && new DirectoryInfo(destination) is { Exists: true, LinkTarget: null })
        {
            foreach (FileSystemInfo inside in folder.GetFileSystemInfos())
                Merge(inside, Path.Combine(destination, inside.Name));

            folder.Delete();
        }
        else
        {
            Move(source.FullName, destination);
        }
    }

    private static string Move(string source, string destination)
    {
        string unused = destination;
        for (int copy = 2; Path.Exists(unused); copy++)
            unused = Path.Combine(Path.GetDirectoryName(destination)!, $"{Path.GetFileNameWithoutExtension(destination)} ({copy}){Path.GetExtension(destination)}");

        Directory.CreateDirectory(Path.GetDirectoryName(unused)!);
        Directory.Move(source, unused);
        return unused;
    }
}
