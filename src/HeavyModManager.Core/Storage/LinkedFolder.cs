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
    /// Makes the folder, or repairs it: missing files are added, and changed ones are moved away and replaced.
    /// </summary>
    /// <remarks>
    /// Files that the player added stay where they are, and files that the store doesn't have are left out.
    /// </remarks>
    /// <param name="manifest">The files the folder should have.</param>
    /// <param name="recoveredFolder">Where changed files go, at the same paths. It's created only if there are any.</param>
    /// <param name="isThorough">Whether to hash the files that look intact too.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Where the changed files are now.</returns>
    /// <exception cref="IOException">A file can't be read, moved or added, or a folder in the way is a link.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder isn't writable.</exception>
    public async Task<IReadOnlyList<string>> RepairAsync(Manifest manifest, string recoveredFolder, bool isThorough = false, CancellationToken cancellationToken = default)
    {
        CreateFolder(path);
        foreach (string folder in manifest.Entries.Keys.SelectMany(Manifest.ParentFolders).Distinct())
            CreateFolder(Path.Combine(path, folder));

        List<string> recovered = [];
        foreach ((string name, ManifestEntry entry) in manifest.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Windows doesn't make a hard link at a path with forward slashes.
            FileInfo file = new(Path.GetFullPath(Path.Combine(path, name)));
            bool isStored = store.Contains(entry.Hash);
            if (Path.Exists(file.FullName) || file.LinkTarget is not null)
            {
                bool isFile = file.Exists && file.LinkTarget is null;
                bool looksIntact = isFile && ObjectStore.LooksIntact(file, entry);
                if (looksIntact && isStored && !isThorough)
                    continue;

                if (isFile && await ObjectStore.HasContentsAsync(file.FullName, entry.Hash, cancellationToken).ConfigureAwait(false))
                {
                    if (looksIntact || !isStored)
                        continue;

                    file.Delete();
                }
                else
                {
                    string destination = Path.GetFullPath(Path.Combine(recoveredFolder, name));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    Directory.Move(file.FullName, destination);
                    recovered.Add(destination);
                }
            }

            if (isStored)
                AddFile(file.FullName, entry.Hash);
        }

        return recovered;
    }

    /// <summary>
    /// Deletes the folder, except for files the player added or changed.
    /// </summary>
    /// <param name="manifest">The files the folder was made with, or <see langword="null"/> if that isn't known.</param>
    /// <returns><see langword="true"/> if the whole folder is gone; <see langword="false"/> if some of the player's files are left.</returns>
    /// <exception cref="IOException">A file is in use.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder isn't writable.</exception>
    public async Task<bool> DeleteAsync(Manifest? manifest)
    {
        DirectoryInfo folder = new(path);
        if (!folder.Exists)
            return true;
        if (folder.LinkTarget is not null)
            return false;

        foreach (FileInfo file in folder.GetFiles("*", everythingInside))
        {
            if (await IsOwnAsync(file, manifest).ConfigureAwait(false))
                file.Delete();
        }

        // The longest paths come first, so a folder is reached after everything in it.
        foreach (DirectoryInfo subfolder in folder.GetDirectories("*", everythingInside).OrderByDescending(subfolder => subfolder.FullName.Length).Append(folder))
        {
            if (!subfolder.EnumerateFileSystemInfos().Any())
                subfolder.Delete();
        }

        return !Directory.Exists(path);
    }

    private async Task<bool> IsOwnAsync(FileInfo file, Manifest? manifest)
    {
        if (manifest is null)
            return ObjectStore.HasAppDate(file);

        string name = Path.GetRelativePath(path, file.FullName).Replace(Path.DirectorySeparatorChar, '/');
        return manifest.Entries.TryGetValue(name, out ManifestEntry entry)
            && (ObjectStore.LooksIntact(file, entry)
                || (file.Length == entry.Size && await ObjectStore.HasContentsAsync(file.FullName, entry.Hash, CancellationToken.None).ConfigureAwait(false)));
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
                ObjectStore.Protect(stagedPath, hash);
                File.Move(stagedPath, file);
            }
            finally
            {
                File.Delete(stagedPath);
            }
        }
    }
}
