using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Storage;
using System.Security.Cryptography;

namespace HeavyModManager.Core.Bases;

/// <summary>
/// One move of a data folder's files to another one. Hold the source's <see cref="DataFolderLock"/> during it.
/// </summary>
/// <param name="source">The full path of the data folder.</param>
/// <param name="destination">The full path of the new one, which doesn't have to exist yet.</param>
/// <param name="bases">The readable bases. The files of their folders aren't moved, because the folders can be made again.</param>
internal sealed class DataFolderMove(string source, string destination, IReadOnlyList<Base> bases)
{
    private const int BufferSize = 1024 * 1024;

    // Anything else in the data folder isn't the app's, or is the settings file.
    private static readonly string[] folders = ["objects", "recovered", "saves", "bases", "builds", "manifests", "tmp"];

    // Links are skipped, because they could lead to files outside the folder.
    private static readonly EnumerationOptions everythingInside = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false,
        RecurseSubdirectories = true,
    };

    private readonly StagingFolder staging = new(destination);
    private readonly ObjectStore store = new(destination);
    private readonly List<string> moved = [];
    private readonly List<string> created = [];

    /// <summary>
    /// Checks whether a folder has the records or files of any game.
    /// </summary>
    public static bool HasGames(string dataFolder) => ListFiles(dataFolder, "manifests").Concat(ListFiles(dataFolder, "bases")).Any();

    /// <summary>
    /// Checks whether a move would go through a link.
    /// </summary>
    /// <param name="source">The full path of the data folder. Links further inside its folders don't count, because they're left behind.</param>
    /// <param name="destination">The full path of the new one.</param>
    public static bool HasLinks(string source, string destination)
    {
        string? link = folders.Append("locks")
            .Select(folder => FindLink(new(Path.Combine(source, folder)), isRecursive: false) ?? FindLink(new(Path.Combine(destination, folder)), isRecursive: true))
            .FirstOrDefault(found => found is not null);
        if (link is null)
            return false;

        Log.Warn($"The data folder can't be moved, because \"{link}\" is a link.");
        return true;
    }

    /// <summary>
    /// Checks whether a move would replace the player's files with different ones. The same files can be there after a crashed move.
    /// </summary>
    /// <param name="source">The full path of the data folder.</param>
    /// <param name="destination">The full path of the new one.</param>
    public static bool HasOtherFiles(string source, string destination)
    {
        string? other = ListFiles(source, "saves").Concat(ListFiles(source, "recovered"))
            .FirstOrDefault(name => File.Exists(Path.Combine(destination, name)) && !HaveSameContents(Path.Combine(source, name), Path.Combine(destination, name)));
        if (other is null)
            return false;

        Log.Warn($"The data folder can't be moved, because \"{destination}\" has a different \"{other}\".");
        return true;
    }

    /// <summary>
    /// Puts every file in the new folder, and then switches to it. If this fails or is cancelled, the new folder is emptied again.
    /// </summary>
    /// <param name="allowLinks">Whether to link files instead of copying them if both folders are on the same drive.</param>
    /// <param name="getFreeSpace">Finds how many bytes are free where a folder is.</param>
    /// <param name="switchTo">Makes the app use the new folder.</param>
    /// <param name="progress">Told about progress at most once per percent.</param>
    /// <param name="cancellationToken">Cancels it, until <paramref name="switchTo"/> is called.</param>
    /// <returns>How much space is missing, or <see langword="null"/> if it worked.</returns>
    public async Task<long?> CopyAsync(bool allowLinks, Func<string, long> getFreeSpace, Action switchTo, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        bool isNew = !Directory.Exists(destination);
        bool isDone = false;
        try
        {
            using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(destination, cancellationToken).ConfigureAwait(false);
            staging.Clear();

            // Preparing the move can recover more files.
            if (HasOtherFiles(source, destination))
                throw new IOException($"\"{destination}\" has other saves or recovered files.");

            (string Name, long Size)[] files = [.. FindFiles().Select(name => (name, new FileInfo(Path.Combine(source, name)).Length))];
            long total = files.Sum(file => file.Size);
            bool canLink = allowLinks && CanLink();
            if (!canLink)
            {
                long missing = files.Where(file => !ObjectStore.HasSize(Path.Combine(destination, file.Name), file.Size)).Sum(file => file.Size) - getFreeSpace(destination);
                if (missing > 0)
                    return missing;
            }

            ProgressReporter reporter = new(progress, total);
            foreach ((string name, long size) in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (canLink && TryLink(name))
                    reporter.Add(size);
                else
                    await CopyAsync(name, size, reporter, cancellationToken).ConfigureAwait(false);

                moved.Add(name);
            }

            cancellationToken.ThrowIfCancellationRequested();
            switchTo();
            isDone = true;
            return null;
        }
        finally
        {
            if (!isDone)
            {
                created.ForEach(StagingFolder.TryDelete);
                CleanUp(destination, deleteRoot: isNew);
            }
        }
    }

    /// <summary>
    /// Deletes the files that were moved.
    /// </summary>
    public void DeleteSource() => moved.ForEach(name => StagingFolder.TryDelete(Path.Combine(source, name)));

    /// <summary>
    /// Deletes the empty folders that are left. Only after releasing the source's lock.
    /// </summary>
    /// <returns><see langword="true"/> if the app's folders aren't all gone; otherwise, <see langword="false"/>.</returns>
    public bool CleanUpSource()
    {
        CleanUp(source, deleteRoot: true);
        return folders.Any(folder => Directory.Exists(Path.Combine(source, folder)));
    }

    // The records go last, so a folder without them only holds what a crashed move left, and can be used again.
    private IEnumerable<string> FindFiles()
    {
        HashSet<string> linked = [.. bases.SelectMany(value => value.Manifest.Entries.Keys.Select(name => Path.GetFullPath(Path.Combine(source, "bases", value.Id, name))))];
        return
        [
            .. ListFiles(source, "objects"),
            .. ListFiles(source, "recovered"),
            .. ListFiles(source, "saves"),
            .. Directory.GetFiles(source, "README.txt").Select(file => Path.GetFileName(file)),
            .. ListFiles(source, "bases").Where(name => !linked.Contains(Path.Combine(source, name))),
            .. ListFiles(source, "manifests"),
        ];
    }

    private static bool HaveSameContents(string first, string second)
    {
        using FileStream firstContents = File.OpenRead(first);
        using FileStream secondContents = File.OpenRead(second);
        return firstContents.Length == secondContents.Length && SHA256.HashData(firstContents).SequenceEqual(SHA256.HashData(secondContents));
    }

    private static string? FindLink(DirectoryInfo folder, bool isRecursive) =>
        folder.LinkTarget is not null ? folder.FullName
        : isRecursive && folder.Exists ? folder.EnumerateDirectories().Select(inside => FindLink(inside, isRecursive)).FirstOrDefault(found => found is not null)
        : null;

    private static IEnumerable<string> ListFiles(string dataFolder, string folder)
    {
        string path = Path.Combine(dataFolder, folder);
        return Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", everythingInside).Select(file => Path.GetRelativePath(dataFolder, file)) : [];
    }

    private bool CanLink()
    {
        string target = new StagingFolder(source).GetNewPath();
        string link = staging.GetNewPath();
        try
        {
            File.WriteAllBytes(target, []);
            new FileInfo(link).CreateAsHardLink(target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Info($"The files will be copied, because they can't be linked: {exception.Message}");
            return false;
        }
        finally
        {
            StagingFolder.TryDelete(link);
            StagingFolder.TryDelete(target);
        }
    }

    // A link keeps the file's protection and date, because it's the same file.
    private bool TryLink(string name)
    {
        string file = Path.Combine(destination, name);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.Delete(file);
            new FileInfo(file).CreateAsHardLink(Path.Combine(source, name));
            created.Add(file);
            return true;
        }
        catch (IOException exception)
        {
            Log.Warn($"Couldn't link \"{name}\", so it will be copied.", exception);
            return false;
        }
    }

    private async Task CopyAsync(string name, long size, ProgressReporter reporter, CancellationToken cancellationToken)
    {
        string file = Path.Combine(destination, name);
        using FileStream contents = new(Path.Combine(source, name), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (name.StartsWith("objects", StringComparison.Ordinal) && ContentHash.TryParse(string.Concat(name.Split(Path.DirectorySeparatorChar).Skip(1)), out ContentHash hash))
        {
            // A crashed move can have stored it already. The store only ever has complete objects.
            if (new FileInfo(file) is { Exists: true } existing && ObjectStore.LooksIntact(existing, new(hash, size)))
            {
                reporter.Add(size);
                created.Add(file);
                return;
            }

            // If the object was damaged, this stores it under another name, and the base shows that it needs repair.
            created.Add(store.GetPath((await store.AddAsync(contents, read => reporter.Add(read), cancellationToken).ConfigureAwait(false)).Hash));
            return;
        }

        string stagedPath = staging.GetNewPath();
        try
        {
            using (FileStream staged = File.Create(stagedPath))
            {
                await contents.CopyToAsync(staged, cancellationToken).ConfigureAwait(false);
                await staged.FlushAsync(cancellationToken).ConfigureAwait(false);
                RandomAccess.FlushToDisk(staged.SafeFileHandle);
            }

            File.SetLastWriteTimeUtc(stagedPath, File.GetLastWriteTimeUtc(contents.Name));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.Move(stagedPath, file, overwrite: true);
            created.Add(file);
            reporter.Add(size);
        }
        finally
        {
            StagingFolder.TryDelete(stagedPath);
        }
    }

    // What can't be deleted stays, because by now the move has either succeeded or failed.
    private static void CleanUp(string dataFolder, bool deleteRoot)
    {
        DataFolderLock.Delete(dataFolder);
        foreach (string folder in folders.Append("locks"))
            TryDeleteEmpty(Path.Combine(dataFolder, folder), isRecursive: true);

        if (deleteRoot)
            TryDeleteEmpty(dataFolder, isRecursive: false);
    }

    private static void TryDeleteEmpty(string folder, bool isRecursive)
    {
        try
        {
            if (!Directory.Exists(folder))
                return;

            // The longest paths come first, so a folder is reached after everything in it.
            string[] inside = isRecursive ? Directory.GetDirectories(folder, "*", everythingInside) : [];
            foreach (string path in inside.OrderByDescending(path => path.Length).Append(folder))
            {
                if (!Directory.EnumerateFileSystemEntries(path).Any())
                    Directory.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't delete the empty folders in \"{folder}\".", exception);
        }
    }
}
