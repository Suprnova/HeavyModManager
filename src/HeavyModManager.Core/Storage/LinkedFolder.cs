namespace HeavyModManager.Core.Storage;

/// <summary>
/// A folder that shows the files of a <see cref="Manifest"/> at their real paths, as links to the objects in the store.
/// </summary>
/// <remarks>
/// It can always be made again, so nothing depends on it. Hold the <see cref="DataFolderLock"/> while changing it.
/// </remarks>
/// <param name="path">The path of the folder.</param>
/// <param name="store">The store that holds the files' contents.</param>
/// <param name="staging">Where files are copied before they're moved into place.</param>
internal sealed class LinkedFolder(string path, ObjectStore store, StagingFolder staging)
{
    // Links are skipped, because they could lead to files outside the folder.
    private static readonly EnumerationOptions everythingInside = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
        RecurseSubdirectories = true,
    };

    /// <summary>
    /// Adds the files that are missing. Files that exist are left alone, even if they were changed.
    /// </summary>
    /// <param name="manifest">The files the folder should have.</param>
    /// <exception cref="IOException">A file can't be added, or a folder in the way is a link.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder isn't writable.</exception>
    public void Create(Manifest manifest)
    {
        CreateFolder(path);
        foreach (string folder in manifest.Entries.Keys.SelectMany(Manifest.ParentFolders).Distinct())
            CreateFolder(Path.Combine(path, folder));

        foreach ((string name, ManifestEntry entry) in manifest.Entries)
        {
            // Windows doesn't make a hard link at a path with forward slashes.
            string file = Path.GetFullPath(Path.Combine(path, name));
            if (!File.Exists(file))
                AddFile(file, entry.Hash);
        }
    }

    /// <summary>
    /// Deletes the folder, except for files the player added or changed.
    /// </summary>
    /// <param name="manifest">The files the folder was made with, or <see langword="null"/> if that isn't known.</param>
    /// <returns><see langword="true"/> if the whole folder is gone; <see langword="false"/> if some of the player's files are left.</returns>
    /// <exception cref="IOException">A file is in use.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder isn't writable.</exception>
    public bool Delete(Manifest? manifest)
    {
        DirectoryInfo folder = new(path);
        if (!folder.Exists)
            return true;
        if (folder.LinkTarget is not null)
            return false;

        foreach (FileInfo file in folder.GetFiles("*", everythingInside).Where(file => IsOwn(file, manifest)))
            file.Delete();

        // The longest paths come first, so a folder is reached after everything in it.
        foreach (DirectoryInfo subfolder in folder.GetDirectories("*", everythingInside).OrderByDescending(subfolder => subfolder.FullName.Length).Append(folder))
        {
            if (!subfolder.EnumerateFileSystemInfos().Any())
                subfolder.Delete();
        }

        return !Directory.Exists(path);
    }

    private bool IsOwn(FileInfo file, Manifest? manifest)
    {
        if (!ObjectStore.HasObjectTime(file))
            return false;

        string name = Path.GetRelativePath(path, file.FullName).Replace(Path.DirectorySeparatorChar, '/');
        return manifest is null || (manifest.Entries.TryGetValue(name, out ManifestEntry entry) && entry.Size == file.Length);
    }

    private static void CreateFolder(string folder)
    {
        if (Directory.CreateDirectory(folder).LinkTarget is not null)
            throw new IOException($"\"{folder}\" is a link.");
    }

    private void AddFile(string file, ContentHash hash)
    {
        try
        {
            new FileInfo(file).CreateAsHardLink(store.GetPath(hash));
        }
        catch (IOException)
        {
            // The drive has no hard links, or the object has as many as NTFS allows.
            string stagedPath = staging.GetNewPath();
            try
            {
                File.Copy(store.GetPath(hash), stagedPath);
                ObjectStore.Protect(stagedPath);
                File.Move(stagedPath, file);
            }
            finally
            {
                File.Delete(stagedPath);
            }
        }
    }
}
