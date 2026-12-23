using HeavyModManager.Core.Discs;
using HeavyModManager.Core.Storage;
using System.Text.Json;

namespace HeavyModManager.Core.Games;

/// <summary>
/// The bases in a data folder.
/// </summary>
public sealed class GameRepository
{
    private readonly string dataFolder;
    private readonly string recordsFolder;
    private readonly string stagingFolder;
    private readonly ObjectStore store;
    private readonly Func<string, long> getFreeSpace;

    /// <summary>
    /// Creates a repository for a data folder, which doesn't have to exist yet.
    /// </summary>
    /// <param name="dataFolder">The path of the data folder.</param>
    public GameRepository(string dataFolder)
        : this(dataFolder, GetFreeSpace)
    {
    }

    internal GameRepository(string dataFolder, Func<string, long> getFreeSpace)
    {
        this.dataFolder = Path.GetFullPath(dataFolder);
        this.getFreeSpace = getFreeSpace;
        recordsFolder = Path.Combine(this.dataFolder, "manifests", "bases");
        stagingFolder = Path.Combine(this.dataFolder, "tmp");
        store = new(this.dataFolder);
    }

    /// <summary>
    /// Imports a game from a disc image or an extracted disc, waiting for any other change to the data folder to finish first.
    /// </summary>
    /// <remarks>
    /// The base is recorded only once all of its files are stored, so a failed or cancelled import never leaves an incomplete one.
    /// </remarks>
    /// <param name="path">The path of the image, or of the folder that holds <c>sys/</c> and <c>files/</c>.</param>
    /// <param name="progress">Told about progress at most once per percent, starting when the wait is over.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The imported base, or why there isn't one.</returns>
    /// <exception cref="IOException">The disc can't be read, or the data folder can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The disc or the data folder isn't accessible.</exception>
    public Task<ImportResult> ImportAsync(string path, IProgress<ImportProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.Run(
            async () =>
            {
                try
                {
                    using IDisc? disc = OpenDisc(path);
                    return disc switch
                    {
                        null => new UnsupportedFormat(),
                        { Id.Game: Game.Unknown } => new NotAGame(),
                        _ => await ImportAsync(disc, GetName(path), progress, cancellationToken).ConfigureAwait(false),
                    };
                }
                catch (InvalidDataException)
                {
                    return new Damaged();
                }
            },
            cancellationToken);

    private async Task<ImportResult> ImportAsync(IDisc disc, string name, IProgress<ImportProgress>? progress, CancellationToken cancellationToken)
    {
        // Checks every path before anything is stored. The hashes aren't known yet.
        _ = new Manifest(disc.Files.Select(file => KeyValuePair.Create(file.Path, new ManifestEntry(default, file.Size))));

        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false);

        long total = disc.Files.Sum(file => file.Size);
        long missing = total - getFreeSpace(dataFolder);
        if (missing > 0)
            return new NotEnoughSpace(missing);

        Manifest manifest = await StoreAsync(disc.Files, total, progress, cancellationToken).ConfigureAwait(false);
        Base imported = Base.Create(name, disc.Id, manifest);
        if (Read(imported.Id) is { } existing)
        {
            // The ID holds only part of the identity, so a disc can be made to share one.
            return existing.Manifest.Identity == manifest.Identity
                ? new AlreadyImported(existing)
                : throw new InvalidDataException($"The disc has the same ID as another base, \"{imported.Id}\".");
        }

        cancellationToken.ThrowIfCancellationRequested();
        Write(imported);
        return new Imported(imported);
    }

    private async Task<Manifest> StoreAsync(IReadOnlyList<DiscFile> files, long total, IProgress<ImportProgress>? progress, CancellationToken cancellationToken)
    {
        Dictionary<string, ManifestEntry> entries = [];
        long completed = 0;
        progress?.Report(new(completed, total));
        foreach (DiscFile file in files)
        {
            using Stream contents = file.OpenRead();
            entries.Add(file.Path, await store.AddAsync(contents, cancellationToken).ConfigureAwait(false));

            long previous = completed;
            completed += file.Size;
            if (completed * 100 / total > previous * 100 / total)
                progress?.Report(new(completed, total));
        }

        return new(entries);
    }

    // An unreadable record counts as missing, so importing the disc again repairs it.
    private Base? Read(string id)
    {
        string path = GetRecordPath(id);
        if (!File.Exists(path))
            return null;

        using FileStream file = File.OpenRead(path);
        try
        {
            BaseRecord? record = JsonSerializer.Deserialize(file, BaseJsonContext.Default.BaseRecord);
            return record is { FormatVersion: BaseRecord.CurrentFormatVersion } ? record.Base : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Write(Base value)
    {
        string stagedPath = Path.Combine(stagingFolder, Path.GetRandomFileName());
        try
        {
            using (FileStream staged = new(stagedPath, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(staged, new(BaseRecord.CurrentFormatVersion, value), BaseJsonContext.Default.BaseRecord);
                staged.Flush(flushToDisk: true);
            }

            Directory.CreateDirectory(recordsFolder);
            File.Move(stagedPath, GetRecordPath(value.Id), overwrite: true);
        }
        finally
        {
            File.Delete(stagedPath);
        }
    }

    private string GetRecordPath(string id) => Path.Combine(recordsFolder, $"{id}.json");

    private static IDisc? OpenDisc(string path) => Directory.Exists(path) ? FolderDisc.TryOpen(path) : GameCubeDisc.TryOpen(path);

    private static string GetName(string path) => Directory.Exists(path) ? new DirectoryInfo(path).Name : Path.GetFileNameWithoutExtension(path);

    // Windows can't look up a network share this way. Running out of space there fails the import instead.
    private static long GetFreeSpace(string folder) =>
        OperatingSystem.IsWindows() && folder.StartsWith(@"\\", StringComparison.Ordinal) ? long.MaxValue : new DriveInfo(folder).AvailableFreeSpace;
}
