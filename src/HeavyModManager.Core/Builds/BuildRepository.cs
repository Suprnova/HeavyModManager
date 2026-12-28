using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Discs.GameCube;
using HeavyModManager.Core.Storage;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace HeavyModManager.Core.Builds;

/// <summary>
/// Manages playable builds in a data folder's <c>builds/</c> folder.
/// </summary>
/// <remarks>
/// Hold the <see cref="DataFolderLock"/> while calling <see cref="GetOrCreateAsync"/> or <see cref="DeleteUnneededAsync"/>.
/// </remarks>
public sealed class BuildRepository
{
    /// <summary>The default disk budget for original-layout disc images (5 GB).</summary>
    public const long DefaultImageBudget = 5L * 1000 * 1000 * 1000;

    // Raise when a fix must rebuild existing builds of that kind.
    private const int FolderBuildVersion = 2;
    private const int OriginalImageBuildVersion = 1;

    private const string ImageFileName = "game.iso";
    private const string FolderLaunchPath = "sys/main.dol";
    private const string HeaderPath = "sys/boot.bin";

    private readonly string dataFolder;
    private readonly string buildsFolder;
    private readonly string locksFolder;
    private readonly long imageBudget;
    private readonly long minimumImageSize;
    private readonly ObjectStore store;
    private readonly StagingFolder staging;

    /// <summary>
    /// Creates a repository for a data folder, which doesn't have to exist yet.
    /// </summary>
    /// <param name="dataFolder">The path of the data folder.</param>
    /// <param name="imageBudget">The maximum total size of cached original-layout images, in bytes.</param>
    public BuildRepository(string dataFolder, long imageBudget = DefaultImageBudget)
        : this(dataFolder, imageBudget, GameCubeImageWriter.StandardImageSize)
    {
    }

    internal BuildRepository(string dataFolder, long imageBudget, long minimumImageSize)
    {
        this.dataFolder = Path.GetFullPath(dataFolder);
        this.imageBudget = imageBudget;
        this.minimumImageSize = minimumImageSize;
        buildsFolder = Path.Combine(this.dataFolder, "builds");
        locksFolder = Path.Combine(this.dataFolder, "locks");
        store = new(this.dataFolder);
        staging = new(this.dataFolder);
    }

    /// <summary>
    /// Computes the key that names a build of a manifest and kind.
    /// </summary>
    public static ContentHash GetKey(Manifest manifest, BuildKind kind)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        int version = kind switch
        {
            BuildKind.Folder => FolderBuildVersion,
            BuildKind.OriginalImage => OriginalImageBuildVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        string input = string.Create(CultureInfo.InvariantCulture, $"{manifest.Identity}\n{kind}\n{version}\n");
        return new(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    }

    /// <summary>
    /// Returns the build for a manifest and kind, creating or repairing it if needed.
    /// </summary>
    /// <param name="manifest">The files of the game.</param>
    /// <param name="kind">How to lay out the build.</param>
    /// <param name="progress">Told about progress at most once per percent.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The build.</returns>
    /// <exception cref="InvalidDataException">An original-layout image can't be written because the manifest or header is invalid.</exception>
    public async Task<Build> GetOrCreateAsync(Manifest manifest, BuildKind kind, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        ContentHash key = GetKey(manifest, kind);
        string folder = Path.Combine(buildsFolder, key.ToString());
        string lockPath = GetLockPath(key);

        if (kind is BuildKind.Folder)
        {
            LinkedFolder linked = new(folder, store, staging);
            await linked.RepairAsync(await MarkHeaderAsync(manifest, cancellationToken).ConfigureAwait(false), GetRecoveredFolder(key), cancellationToken: cancellationToken).ConfigureAwait(false);
            return new(key, kind, folder, Path.Combine(folder, FolderLaunchPath.Replace('/', Path.DirectorySeparatorChar)), lockPath);
        }

        string imagePath = Path.Combine(folder, ImageFileName);
        FileInfo existing = new(imagePath);
        if (!existing.Exists || !ObjectStore.LooksIntact(existing, new(key, existing.Length)))
        {
            long newSize = GameCubeImageWriter.GetImageLength(manifest, store, minimumImageSize);
            await EvictImagesAsync(key, newSize).ConfigureAwait(false);

            string stagedPath = staging.GetNewPath();
            try
            {
                await GameCubeImageWriter.WriteAsync(manifest, store, stagedPath, minimumImageSize, progress, cancellationToken).ConfigureAwait(false);
                ObjectStore.Protect(stagedPath, key);
                Directory.CreateDirectory(folder);
                File.Move(stagedPath, imagePath, overwrite: true);
            }
            finally
            {
                StagingFolder.TryDelete(stagedPath);
            }
        }

        return new(key, kind, folder, imagePath, lockPath);
    }

    /// <summary>
    /// Deletes builds and their lock files that belong to none of the given manifests, skipping any currently in use.
    /// </summary>
    /// <remarks>
    /// Files the player added to a build folder are moved to <c>recovered/builds/</c>.
    /// Folders whose name isn't a <see cref="ContentHash"/> are left alone.
    /// </remarks>
    /// <param name="needed">The manifests whose builds should be kept.</param>
    /// <returns>A task that completes when the builds are deleted.</returns>
    public async Task DeleteUnneededAsync(IEnumerable<Manifest> needed)
    {
        ArgumentNullException.ThrowIfNull(needed);

        HashSet<ContentHash> neededKeys =
        [
            .. needed.SelectMany(manifest => (ContentHash[])[GetKey(manifest, BuildKind.Folder), GetKey(manifest, BuildKind.OriginalImage)]),
        ];

        if (Directory.Exists(buildsFolder))
        {
            foreach (string folder in Directory.GetDirectories(buildsFolder))
            {
                if (!ContentHash.TryParse(Path.GetFileName(folder), out ContentHash key) || neededKeys.Contains(key))
                    continue;

                await TryDeleteAsync(key, folder).ConfigureAwait(false);
            }
        }

        if (Directory.Exists(locksFolder))
        {
            foreach (string file in Directory.GetFiles(locksFolder, "*.lock"))
            {
                if (!ContentHash.TryParse(Path.GetFileNameWithoutExtension(file), out ContentHash key) || neededKeys.Contains(key))
                    continue;

                if (!Build.IsRunning(file))
                    StagingFolder.TryDelete(file);
            }
        }
    }

    /// <summary>
    /// Checks whether an emulator is running the build for a manifest and kind. The build doesn't have to exist.
    /// </summary>
    /// <param name="manifest">The files of the game.</param>
    /// <param name="kind">How the build is laid out.</param>
    /// <returns><see langword="true"/> if the build is running; otherwise, <see langword="false"/>.</returns>
    public bool IsInUse(Manifest manifest, BuildKind kind) => Build.IsRunning(GetLockPath(GetKey(manifest, kind)));

    /// <summary>
    /// Checks whether any build in this data folder is currently in use.
    /// </summary>
    public bool IsAnyInUse()
    {
        if (!Directory.Exists(locksFolder))
            return false;

        foreach (string file in Directory.GetFiles(locksFolder, "*.lock"))
        {
            if (ContentHash.TryParse(Path.GetFileNameWithoutExtension(file), out _) && Build.IsRunning(file))
                return true;
        }

        return false;
    }

    // RetroAchievements identifies a disc by its header and layout. Dolphin lays out every folder the same way, so without a mark one can pass for another game.
    private async Task<Manifest> MarkHeaderAsync(Manifest manifest, CancellationToken cancellationToken)
    {
        if (!manifest.Entries.TryGetValue(HeaderPath, out ManifestEntry entry) || entry.Size is not GameCubeHeader.BootSize || !store.Contains(entry.Hash))
            return manifest;

        byte[] header = await File.ReadAllBytesAsync(store.GetPath(entry.Hash), cancellationToken).ConfigureAwait(false);
        "HeavyModManager"u8.CopyTo(header.AsSpan(GameCubeHeader.BootTitleEndOffset));
        using MemoryStream contents = new(header);
        ManifestEntry marked = await store.AddAsync(contents, cancellationToken).ConfigureAwait(false);
        return new(manifest.Entries.Select(file => file.Key == HeaderPath ? new(file.Key, marked) : file));
    }

    private async Task EvictImagesAsync(ContentHash incomingKey, long incomingSize)
    {
        if (!Directory.Exists(buildsFolder))
            return;

        List<(ContentHash Key, string Folder, long Size, DateTime LastLaunch)> images = [];
        long total = incomingSize;
        foreach (string folder in Directory.GetDirectories(buildsFolder))
        {
            if (!ContentHash.TryParse(Path.GetFileName(folder), out ContentHash key) || key == incomingKey)
                continue;

            FileInfo image = new(Path.Combine(folder, ImageFileName));
            if (!image.Exists)
                continue;

            total += image.Length;
            string lockPath = GetLockPath(key);
            DateTime lastLaunch = File.Exists(lockPath) ? File.GetLastWriteTimeUtc(lockPath) : DateTime.MinValue;
            images.Add((key, folder, image.Length, lastLaunch));
        }

        foreach ((ContentHash key, string folder, long size, _) in images.OrderBy(item => item.LastLaunch))
        {
            if (total <= imageBudget)
                break;

            if (await TryDeleteAsync(key, folder).ConfigureAwait(false))
                total -= size;
        }
    }

    // The caller has the data folder's lock, so the build can't be launched in the meantime.
    private async Task<bool> TryDeleteAsync(ContentHash key, string folder)
    {
        if (Build.IsRunning(GetLockPath(key)))
            return false;

        try
        {
            if (!await new LinkedFolder(folder, store, staging).DeleteAsync(manifest: null).ConfigureAwait(false))
                GetRecoveredFolder(key).AddAll(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't delete build {key}.", exception);
            return false;
        }

        StagingFolder.TryDelete(GetLockPath(key));
        return true;
    }

    private RecoveredFolder GetRecoveredFolder(ContentHash key) => new(Path.Combine(dataFolder, "recovered", "builds", key.ToString()));

    private string GetLockPath(ContentHash key) => Path.Combine(locksFolder, $"{key}.lock");
}
