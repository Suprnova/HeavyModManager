using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Discs;
using HeavyModManager.Core.Discs.GameCube;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using System.Collections.Concurrent;

namespace HeavyModManager.Core.Bases;

/// <summary>
/// The bases in a data folder.
/// </summary>
public sealed class BaseRepository
{
    // Most of an import is spent waiting for the drive, which gets more done with several files at once.
    private const int FilesReadAtOnce = 4;

    private readonly string dataFolder;
    private readonly string basesFolder;
    private readonly StagingFolder staging;
    private readonly ObjectStore store;
    private readonly BaseRecords records;
    private readonly BuildRepository builds;
    private readonly DataFolderReadme readme;
    private readonly Func<string?, DiscId, string> getDefaultName;
    private readonly Func<string, long> getFreeSpace;

    /// <summary>
    /// Creates a repository for a data folder, which doesn't have to exist yet.
    /// </summary>
    /// <param name="dataFolder">The path of the data folder.</param>
    /// <param name="readme">What <c>README.txt</c> in the data folder tells the player, in their language.</param>
    /// <param name="getDefaultName">Names a new base from the title the game gives itself, which is <see langword="null"/> if it has none, and from what its disc is.</param>
    public BaseRepository(string dataFolder, string readme, Func<string?, DiscId, string> getDefaultName)
        : this(dataFolder, readme, getDefaultName, GetFreeSpace)
    {
    }

    internal BaseRepository(string dataFolder, string readme, Func<string?, DiscId, string> getDefaultName, Func<string, long> getFreeSpace)
    {
        ArgumentNullException.ThrowIfNull(readme);
        ArgumentNullException.ThrowIfNull(getDefaultName);

        this.dataFolder = Path.GetFullPath(dataFolder);
        this.getDefaultName = getDefaultName;
        this.getFreeSpace = getFreeSpace;
        basesFolder = Path.Combine(this.dataFolder, "bases");
        staging = new(this.dataFolder);
        store = new(this.dataFolder);
        records = new(this.dataFolder, staging);
        builds = new(this.dataFolder);
        this.readme = new(this.dataFolder, readme, staging);
    }

    /// <summary>
    /// Imports a game from a disc image or an extracted disc, waiting for any other change to the data folder to finish first.
    /// </summary>
    /// <remarks>
    /// The base is recorded only once all of its files are stored, so a failed or cancelled import never leaves an incomplete one.
    /// It also gets a folder in <c>bases/</c> that shows its files, if the drive has hard links. The import succeeds even if that folder can't be made.
    /// </remarks>
    /// <param name="path">The path of the image, or of the folder that holds <c>sys/</c> and <c>files/</c>.</param>
    /// <param name="progress">Told about progress at most once per percent, starting when the wait is over.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The imported base, or why there isn't one.</returns>
    /// <exception cref="IOException">The disc can't be read, or the data folder can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The disc or the data folder isn't accessible.</exception>
    public Task<ImportResult> ImportAsync(string path, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default) =>
        OpenAsync(path, disc => ImportAsync(disc, GetFileName(path), known: null, progress, cancellationToken), cancellationToken);

    /// <summary>
    /// Restores the files a base has lost, or its record, from a copy of its disc, waiting for any other change to the data folder to finish first.
    /// </summary>
    /// <remarks>
    /// Only the lost files are read. If the base's record is lost, the whole disc is, because nothing else says which files the base needs.
    /// </remarks>
    /// <param name="id">The ID of the base.</param>
    /// <param name="path">The path of the image, or of the folder that holds <c>sys/</c> and <c>files/</c>.</param>
    /// <param name="progress">Told about progress at most once per percent, starting when it's known how much there is to read.</param>
    /// <param name="cancellationToken">Cancels the repair. Files already restored are kept.</param>
    /// <returns><see cref="Repaired"/>, or why the base wasn't. <see cref="WrongDisc"/> means that the disc doesn't have the files.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> can't be the name of a record.</exception>
    /// <exception cref="IOException">The disc can't be read, or the data folder can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The disc or the data folder isn't accessible.</exception>
    public Task<ImportResult> RepairAsync(string id, string path, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ThrowIfNotAName(id);
        return OpenAsync(path, disc => RepairAsync(id, disc, GetFileName(path), progress, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// Reads the record of every base. This doesn't wait for other changes to the data folder.
    /// </summary>
    /// <returns>The bases, and the ones whose records can't be used.</returns>
    /// <exception cref="IOException">The data folder can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't accessible.</exception>
    public BaseCatalog Load()
    {
        List<Base> bases = [];
        List<UnreadableBase> unreadable = [];
        foreach (string id in FindIds())
        {
            (Base? found, UnreadableBaseReason? reason) = records.TryRead(id);
            if (found is not null)
                bases.Add(found);
            else if (reason is { } known)
                unreadable.Add(new(id, known));
        }

        return new(bases, unreadable);
    }

    /// <summary>
    /// Checks whether every file of a base is there, or can be restored from the folder of a base that has it. This changes nothing and doesn't wait for other changes to the data folder.
    /// </summary>
    /// <remarks>
    /// It only looks at sizes. <see cref="VerifyAsync"/> finds files whose contents are wrong, and deletes them, so they're missing from then on.
    /// </remarks>
    /// <param name="value">The base.</param>
    /// <returns><see langword="false"/> if the base's disc has to be imported again; otherwise, <see langword="true"/>.</returns>
    public bool IsComplete(Base value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Lazy<IReadOnlyList<Base>> bases = new(() => Load().Bases);
        return value.Manifest.Entries.Values
            .Distinct()
            .All(entry => FindCopies(value, entry, bases)
                .Select(copy => copy.File)
                .Prepend(store.GetPath(entry.Hash))
                .Any(file => ObjectStore.HasSize(file, entry.Size)));
    }

    /// <summary>
    /// Gets where a base's files can be browsed. There's no folder if it was deleted, or if the drive doesn't have hard links.
    /// </summary>
    /// <param name="id">The ID of the base.</param>
    /// <returns>The path of the folder.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> can't be the name of a record.</exception>
    public string GetFolderPath(string id)
    {
        ThrowIfNotAName(id);
        return Path.Combine(basesFolder, id);
    }

    /// <summary>
    /// Changes a base's name, waiting for any other change to the data folder to finish first. Its ID stays the same.
    /// </summary>
    /// <param name="id">The ID of the base.</param>
    /// <param name="name">The new name. Spaces around it are left out.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Whether the base was renamed. Names that differ only in case count as the same.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> can't be the name of a record, or <paramref name="name"/> is empty.</exception>
    /// <exception cref="IOException">The record is in use.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't writable.</exception>
    public Task<RenameResult> RenameAsync(string id, string name, CancellationToken cancellationToken = default)
    {
        ThrowIfNotAName(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Task.Run<RenameResult>(
            async () =>
            {
                using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false);
                (Base? found, UnreadableBaseReason? reason) = records.TryRead(id);
                if (found is null)
                    return new NotRenamed(reason ?? UnreadableBaseReason.Damaged);

                Base renamed = found with { Name = name.Trim() };
                if (Load().Bases.Any(other => other.Id != id && other.Name.Equals(renamed.Name, StringComparison.OrdinalIgnoreCase)))
                    return new NameTaken();

                records.Write(renamed);
                return new Renamed(renamed);
            },
            cancellationToken);
    }

    /// <summary>
    /// Deletes a base and the stored files that nothing else needs, waiting for any other change to the data folder to finish first.
    /// </summary>
    /// <remarks>
    /// Files the player added to the base's folder, or changed there, are moved to <c>recovered/</c>.
    /// While another base is unreadable, the stored files stay until <see cref="CleanUpAsync"/> runs after it's repaired or deleted.
    /// </remarks>
    /// <param name="id">The ID of the base, which can be an unreadable one.</param>
    /// <param name="cancellationToken">Stops waiting. A deletion that has started always finishes.</param>
    /// <returns>A task that completes when the base is deleted.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> can't be the name of a record.</exception>
    /// <exception cref="IOException">The record or a file in the base's folder is in use. The base may still exist, and can be deleted again.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't writable.</exception>
    public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        ThrowIfNotAName(id);
        return Task.Run(
            async () =>
            {
                using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false);

                // The record goes last, so a deletion that fails can be tried again. Any other folder is the player's own.
                if (Base.IsId(id))
                    await DeleteFolderAsync(id, records.TryRead(id).Base?.Manifest).ConfigureAwait(false);

                records.Delete(id);
                await SweepAsync().ConfigureAwait(false);
            },
            cancellationToken);
    }

    /// <summary>
    /// Checks a base without reading files that look intact, and repairs what it can. Meant for before the base is played or its folder is opened.
    /// </summary>
    /// <remarks>
    /// Files the player changed in the base's folder are moved to <c>recovered/</c> and replaced. Files the player added stay.
    /// If a lost file is also in other bases, their damaged copies of it are moved there too, so <see cref="IsComplete"/> is <see langword="false"/> for all of them.
    /// </remarks>
    /// <param name="id">The ID of the base.</param>
    /// <param name="restoreFolder">Whether to make the base's folder again if all of it is gone, instead of returning <see cref="FolderDeleted"/>.</param>
    /// <param name="cancellationToken">Cancels the check. Repairs already made are kept.</param>
    /// <returns>What was found.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> can't be the name of a record.</exception>
    /// <exception cref="IOException">A file is in use or can't be read, or a link is in the way.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't accessible.</exception>
    public Task<BaseCheckResult> CheckAsync(string id, bool restoreFolder = false, CancellationToken cancellationToken = default) =>
        CheckAsync(id, restoreFolder, isThorough: false, progress: null, cancellationToken);

    /// <summary>
    /// Checks a base by reading all of its files, and repairs what it can. This also finds damage that <see cref="CheckAsync(string, bool, CancellationToken)"/> can't.
    /// </summary>
    /// <param name="id">The ID of the base.</param>
    /// <param name="restoreFolder">Whether to make the base's folder again if all of it is gone, instead of returning <see cref="FolderDeleted"/>.</param>
    /// <param name="progress">Told about progress at most once per percent.</param>
    /// <param name="cancellationToken">Cancels the check. Repairs already made are kept.</param>
    /// <inheritdoc cref="CheckAsync(string, bool, CancellationToken)"/>
    public Task<BaseCheckResult> VerifyAsync(string id, bool restoreFolder = false, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default) =>
        CheckAsync(id, restoreFolder, isThorough: true, progress, cancellationToken);

    /// <summary>
    /// Deletes what crashed or cancelled operations left behind, unless the data folder is being changed. Meant for when the app starts.
    /// </summary>
    /// <remarks>
    /// This also updates <c>README.txt</c> if the app's text for it has changed, but doesn't bring back one the player deleted.
    /// </remarks>
    /// <returns><see langword="true"/> if the cleanup ran; <see langword="false"/> if another operation holds the <see cref="DataFolderLock"/>.</returns>
    /// <exception cref="IOException">The data folder can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't accessible.</exception>
    public Task<bool> CleanUpAsync() =>
        Task.Run(async () =>
        {
            if (!Directory.Exists(dataFolder))
                return true;

            using DataFolderLock? dataLock = DataFolderLock.TryAcquire(dataFolder);
            if (dataLock is null)
                return false;

            staging.Clear();
            readme.UpdateExisting();
            await SweepAsync().ConfigureAwait(false);
            return true;
        });

    /// <summary>
    /// Checks whether the data folder can be moved to a folder.
    /// </summary>
    /// <param name="destination">The full path of the new data folder.</param>
    /// <returns>Why it can't, or <see langword="null"/> if it can.</returns>
    /// <exception cref="IOException">The folder can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder isn't accessible.</exception>
    public MoveProblem? CheckMove(string destination) =>
        Path.GetRelativePath(dataFolder, destination) is "." ? MoveProblem.SameFolder
        : IsInside(destination) ? MoveProblem.InsideItself
        : DataFolderMove.HasGames(destination) ? MoveProblem.HasGames
        : DataFolderMove.HasLinks(dataFolder, destination) ? MoveProblem.HasLinks
        : DataFolderMove.HasOtherFiles(dataFolder, destination) ? MoveProblem.HasOtherFiles
        : null;

    /// <summary>
    /// Moves everything the app keeps in the data folder to another one, waiting for any other change to it to finish first.
    /// </summary>
    /// <remarks>
    /// The old folder stays complete until <paramref name="switchTo"/> has returned, so a failed or cancelled move changes nothing.
    /// One that crashed can be started again, and continues with the files it had moved.
    /// Files that the app doesn't know, and links, stay behind. This repository can't be used after a successful move.
    /// </remarks>
    /// <param name="destination">The full path of the new data folder. <see cref="CheckMove"/> has to allow it.</param>
    /// <param name="switchTo">Makes the app use the new folder from now on. If it throws, the move fails.</param>
    /// <param name="progress">Told about progress at most once per percent.</param>
    /// <param name="cancellationToken">Cancels the move, until <paramref name="switchTo"/> is called.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentException">The data folder can't be moved to <paramref name="destination"/>.</exception>
    /// <exception cref="IOException">A file can't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">One of the folders isn't accessible.</exception>
    public Task<MoveResult> MoveAsync(string destination, Action switchTo, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default) =>
        MoveAsync(destination, switchTo, allowLinks: true, progress, cancellationToken);

    internal Task<MoveResult> MoveAsync(string destination, Action switchTo, bool allowLinks, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(switchTo);
        return Task.Run<MoveResult>(
            async () =>
            {
                if (CheckMove(destination) is { } problem)
                    throw new ArgumentException($"The data folder can't be moved to \"{destination}\": {problem}.", nameof(destination));

                using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false);
                if (builds.IsAnyInUse())
                    throw new IOException("A game is running from this data folder. Close it before moving the folder.");

                // From here on, the folders hold nothing that the store doesn't have too, except for the player's own files.
                IReadOnlyList<Base> bases = Load().Bases;
                foreach (Base value in bases)
                    await CheckFilesAsync(value, Directory.Exists(Path.Combine(basesFolder, value.Id)), isThorough: false, progress: null, cancellationToken).ConfigureAwait(false);

                // They can be made again. The player's files in them go to recovered/, which is moved.
                await builds.DeleteUnneededAsync([]).ConfigureAwait(false);

                DataFolderMove move = new(dataFolder, destination, bases);
                if (await move.CopyAsync(allowLinks, getFreeSpace, switchTo, progress, cancellationToken).ConfigureAwait(false) is { } missing)
                    return new MoveNeedsSpace(missing);

                BaseRepository moved = new(destination, readme.Text, getDefaultName, getFreeSpace);
                foreach (Base value in bases)
                    await moved.CreateFolderAsync(value).ConfigureAwait(false);

                move.DeleteSource();
                foreach (Base value in bases)
                    await TryDeleteFolderAsync(value).ConfigureAwait(false);

                staging.Clear();
                dataLock.Dispose();
                return new Moved(move.CleanUpSource());
            },
            cancellationToken);
    }

    private async Task TryDeleteFolderAsync(Base value)
    {
        try
        {
            await GetFolder(value.Id).DeleteAsync(value.Manifest).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't delete the old folder of base {value.Id}.", exception);
        }
    }

    internal static void ThrowIfNotAName(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!BaseRecords.IsName(id))
            throw new ArgumentException($"\"{id}\" can't be the name of a record.", nameof(id));
    }

    private Task<BaseCheckResult> CheckAsync(string id, bool restoreFolder, bool isThorough, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        ThrowIfNotAName(id);
        return Task.Run<BaseCheckResult>(
            async () =>
            {
                using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false);
                (Base? found, UnreadableBaseReason? reason) = records.TryRead(id);
                if (found is null)
                    return new Unreadable(reason ?? UnreadableBaseReason.Damaged);

                bool hasFolder = staging.SupportsHardLinks();
                if (hasFolder && !restoreFolder && !Directory.Exists(Path.Combine(basesFolder, id)))
                    return new FolderDeleted();

                return await CheckFilesAsync(found, hasFolder, isThorough, progress, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
    }

    private async Task<Checked> CheckFilesAsync(Base value, bool hasFolder, bool isThorough, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        IEnumerable<ManifestEntry> files = value.Manifest.Entries.Values;
        ProgressReporter reporter = new(progress, files.Distinct().Sum(file => file.Size) + (hasFolder ? files.Sum(file => file.Size) : 0));

        // Objects come first, because one can be restored from the folder, and the folder is repaired from them.
        IReadOnlyList<string> lost = await CheckObjectsAsync(value, isThorough, reporter.Add, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<string> recovered = hasFolder
            ? await GetFolder(value.Id).RepairAsync(value.Manifest, GetRecoveredFolder(value.Id), isThorough, reporter.Add, cancellationToken).ConfigureAwait(false)
            : [];
        LogFiles($"Files in the folder of base {value.Id} were changed, and moved to \"recovered\"", recovered);
        return new(recovered, lost);
    }

    private static void LogFiles(string problem, IReadOnlyList<string> files)
    {
        if (files.Count > 0)
            Log.Warn($"{problem} ({files.Count}): {string.Join(", ", files.Take(20))}{(files.Count > 20 ? ", ..." : "")}");
    }

    private async Task<IReadOnlyList<string>> CheckObjectsAsync(Base value, bool isThorough, Action<long>? onChecked, CancellationToken cancellationToken)
    {
        List<string> lost = [];
        Lazy<IReadOnlyList<Base>> bases = new(() => Load().Bases);
        foreach (IGrouping<ManifestEntry, string> paths in value.Manifest.Entries.GroupBy(file => file.Value, file => file.Key))
        {
            if (!await store.CheckAsync(paths.Key, isThorough, cancellationToken).ConfigureAwait(false)
                && !await RestoreAsync(value, paths.Key, bases, cancellationToken).ConfigureAwait(false))
            {
                lost.AddRange(paths);
            }

            onChecked?.Invoke(paths.Key.Size);
        }

        LogFiles($"Base {value.Id} has missing or damaged files", lost);
        return lost;
    }

    // The folder of any base that has the file can still hold the contents of an object that's gone.
    private async Task<bool> RestoreAsync(Base value, ManifestEntry entry, Lazy<IReadOnlyList<Base>> bases, CancellationToken cancellationToken)
    {
        List<(string Id, string Name, string File)> damaged = [];
        foreach ((string Id, string Name, string File) copy in FindCopies(value, entry, bases).Where(copy => File.Exists(copy.File)))
        {
            if (!await ObjectStore.HasContentsAsync(copy.File, entry.Hash, cancellationToken).ConfigureAwait(false))
            {
                damaged.Add(copy);
                continue;
            }

            using FileStream contents = File.OpenRead(copy.File);
            await store.AddAsync(contents, cancellationToken).ConfigureAwait(false);
            return true;
        }

        // The other bases have lost it too. Without this, their damaged copies would make them look complete.
        foreach ((string id, string name, string file) in damaged.Where(copy => copy.Id != value.Id))
            GetRecoveredFolder(id).Add(file, name);

        return false;
    }

    // The base's own folder comes first, because the others are only read if they're needed.
    private IEnumerable<(string Id, string Name, string File)> FindCopies(Base value, ManifestEntry entry, Lazy<IReadOnlyList<Base>> bases)
    {
        foreach (string name in FindNames(value))
            yield return (value.Id, name, Path.Combine(basesFolder, value.Id, name));

        foreach (Base other in bases.Value.Where(other => other.Id != value.Id))
        {
            foreach (string name in FindNames(other))
                yield return (other.Id, name, Path.Combine(basesFolder, other.Id, name));
        }

        IEnumerable<string> FindNames(Base owner) => owner.Manifest.Entries
            .Where(file => file.Value == entry && !GetFolder(owner.Id).IsBehindALink(file.Key))
            .Select(file => file.Key);
    }

    // If the disc's files are already known, only the ones that the store doesn't have are read.
    private async Task<ImportResult> ImportAsync(IDisc disc, string fileName, Manifest? known, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false);

        HashSet<string> stored = [.. known?.Entries.Where(file => store.HasIntact(file.Value)).Select(file => file.Key) ?? []];
        long total = disc.Files.Where(file => !stored.Contains(file.Path)).Sum(file => file.Size);
        long missing = total - getFreeSpace(dataFolder);
        if (missing > 0)
            return new NotEnoughSpace(missing);

        // Storing the files repairs a base, so what was wrong has to be known first.
        BaseCatalog catalog = Load();
        HashSet<string> damaged = [.. catalog.Unreadable.Select(found => found.Id), .. catalog.Bases.Where(found => found.Disc == disc.Id && !IsComplete(found)).Select(found => found.Id)];

        string name = MakeUnique(getDefaultName(await ReadTitleAsync(disc, cancellationToken).ConfigureAwait(false), disc.Id), catalog.Bases);
        ProgressReporter reporter = new(progress, total);
        Manifest manifest = await ReadAsync(
            disc.Files,
            async (file, contents, token) => stored.Contains(file.Path) ? known!.Entries[file.Path] : await store.AddAsync(contents, size => reporter.Add(size), token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        bool isFromImage = disc is GameCubeDisc;
        Base imported = Base.Create(name, disc.Id, manifest, fileName, isFromImage);
        (Base? existing, UnreadableBaseReason? reason) = records.Read(imported.Id);
        if (reason is UnreadableBaseReason.NewerFormat)
            return new NewerFormat();

        if (existing is not null)
        {
            // The ID holds only part of the identity, so a disc can be made to share one.
            if (existing.Manifest.Identity != manifest.Identity)
                throw new InvalidDataException($"The disc has the same ID as another base, \"{imported.Id}\".");

            if (isFromImage && !existing.IsFromImage)
            {
                existing = existing with { IsFromImage = true };
                records.Write(existing);
            }

            await CreateFolderAsync(existing).ConfigureAwait(false);
            return damaged.Contains(existing.Id) ? new Repaired(existing) : new AlreadyImported(existing);
        }

        cancellationToken.ThrowIfCancellationRequested();
        records.Write(imported);
        await CreateFolderAsync(imported).ConfigureAwait(false);
        return damaged.Contains(imported.Id) ? new Repaired(imported) : new Imported(imported);
    }

    private Task<ImportResult> OpenAsync(string path, Func<IDisc, Task<ImportResult>> use, CancellationToken cancellationToken) =>
        Task.Run(
            async () =>
            {
                if (IsOwnFolder(path))
                    return new OwnFolder();

                try
                {
                    using IDisc? disc = OpenDisc(path);
                    if (disc is null)
                        return new UnsupportedFormat();
                    if (disc.Id.Game is Game.Unknown)
                    {
                        Log.Warn($"\"{path}\" is a disc of an unsupported game, {disc.Id.RawId}.");
                        return new NotAGame();
                    }

                    // Checks every path before anything is stored. The hashes aren't known yet.
                    _ = new Manifest(disc.Files.Select(file => KeyValuePair.Create(file.Path, new ManifestEntry(default, file.Size))));
                    return await use(disc).ConfigureAwait(false);
                }
                catch (InvalidDataException exception)
                {
                    Log.Warn($"\"{path}\" is damaged.", exception);
                    return new Damaged();
                }
            },
            cancellationToken);

    private async Task<ImportResult> RepairAsync(string id, IDisc disc, string fileName, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        using (await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false))
        {
            if (records.Read(id).Base is { } found)
                return await RestoreAsync(found, disc, progress, cancellationToken).ConfigureAwait(false);
        }

        Manifest manifest = await ReadAsync(disc.Files, (_, contents, token) => ObjectStore.HashAsync(contents, token), cancellationToken).ConfigureAwait(false);
        string discId = Base.Create(fileName, disc.Id, manifest).Id;
        if (discId == id)
            return await ImportAsync(disc, fileName, manifest, progress, cancellationToken).ConfigureAwait(false);

        Log.Warn($"\"{fileName}\" can't repair base {id}, because it's base {discId}.");
        return new WrongDisc();
    }

    private async Task<ImportResult> RestoreAsync(Base value, IDisc disc, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lost = await CheckObjectsAsync(value, isThorough: false, onChecked: null, cancellationToken).ConfigureAwait(false);
        Dictionary<string, DiscFile> files = disc.Files.ToDictionary(file => file.Path);
        (ManifestEntry Entry, DiscFile? File)[] sources =
        [
            .. lost
                .GroupBy(path => value.Manifest.Entries[path])
                .Select(paths => (paths.Key, paths.Select(path => files.GetValueOrDefault(path)).FirstOrDefault(file => file?.Size == paths.Key.Size))),
        ];

        int unavailable = sources.Count(source => source.File is null);
        if (unavailable > 0)
        {
            Log.Warn($"The disc, {disc.Id.RawId}, can't repair base {value.Id}, because it doesn't have {unavailable} of the {sources.Length} lost files in the right size.");
            return new WrongDisc();
        }

        long total = sources.Sum(source => source.Entry.Size);
        long missing = total - getFreeSpace(dataFolder);
        if (missing > 0)
            return new NotEnoughSpace(missing);

        ProgressReporter reporter = new(progress, total);
        foreach ((ManifestEntry entry, DiscFile? file) in sources)
        {
            using Stream contents = file!.OpenRead();
            if (await store.AddAsync(contents, size => reporter.Add(size), cancellationToken).ConfigureAwait(false) != entry)
            {
                Log.Warn($"The disc, {disc.Id.RawId}, can't repair base {value.Id}, because its \"{file.Path}\" is different.");
                await SweepAsync().ConfigureAwait(false);
                return new WrongDisc();
            }
        }

        await CreateFolderAsync(value).ConfigureAwait(false);
        return new Repaired(value);
    }

    private static string MakeUnique(string name, IEnumerable<Base> others)
    {
        HashSet<string> taken = [with(StringComparer.OrdinalIgnoreCase), .. others.Select(other => other.Name)];
        string unique = name;
        for (int number = 1; taken.Contains(unique); number++)
            unique = $"{name} ({number})";

        return unique;
    }

    private static async Task<string?> ReadTitleAsync(IDisc disc, CancellationToken cancellationToken)
    {
        if (disc.Files.FirstOrDefault(file => file.Path.Equals(GameCubeBanner.Path, StringComparison.OrdinalIgnoreCase)) is not { Size: >= GameCubeBanner.Size } file)
            return null;

        byte[] banner = new byte[GameCubeBanner.Size];
        using Stream contents = file.OpenRead();
        await contents.ReadExactlyAsync(banner, cancellationToken).ConfigureAwait(false);
        return GameCubeBanner.ReadTitle(banner, disc.Id.Region);
    }

    private static async Task<Manifest> ReadAsync(IReadOnlyList<DiscFile> files, Func<DiscFile, Stream, CancellationToken, Task<ManifestEntry>> read, CancellationToken cancellationToken)
    {
        ConcurrentBag<KeyValuePair<string, ManifestEntry>> entries = [];
        ParallelOptions options = new() { MaxDegreeOfParallelism = FilesReadAtOnce, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(files, options, async (file, token) =>
        {
            using Stream contents = file.OpenRead();
            entries.Add(new(file.Path, await read(file, contents, token).ConfigureAwait(false)));
        }).ConfigureAwait(false);

        return new(entries);
    }

    // A base's folder without a record means the record was lost. Other folders there are the player's own.
    private SortedSet<string> FindIds() =>
    [
        with(StringComparer.OrdinalIgnoreCase),
        .. records.FindIds(),
        .. Directory.Exists(basesFolder) ? Directory.GetDirectories(basesFolder).Select(folder => Path.GetFileName(folder)).Where(Base.IsId) : [],
    ];

    // Without the records folder, the records were lost rather than deleted by the player in the app.
    private async Task SweepAsync()
    {
        if (!records.Exist || Load() is not { Unreadable: [], Bases: var bases })
            return;

        // Their links would keep the deleted files on the drive.
        await builds.DeleteUnneededAsync(bases.Select(found => found.Manifest)).ConfigureAwait(false);
        store.Sweep(bases.SelectMany(found => found.Manifest.Entries.Values).Select(entry => entry.Hash).ToHashSet());
    }

    // The base is complete without its folder, so a failure here doesn't fail the import.
    private async Task CreateFolderAsync(Base value)
    {
        readme.Write();
        try
        {
            // Without hard links, the folder would be a second full copy.
            if (staging.SupportsHardLinks())
                await GetFolder(value.Id).RepairAsync(value.Manifest, GetRecoveredFolder(value.Id)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't make the folder of base {value.Id}.", exception);
        }
    }

    // A folder left in bases/ would look like a base that lost its record.
    private async Task DeleteFolderAsync(string id, Manifest? manifest)
    {
        if (!await GetFolder(id).DeleteAsync(manifest).ConfigureAwait(false))
            GetRecoveredFolder(id).AddAll(Path.Combine(basesFolder, id));
    }

    private RecoveredFolder GetRecoveredFolder(string id) => new(Path.Combine(dataFolder, "recovered", id));

    private LinkedFolder GetFolder(string id) => new(Path.Combine(basesFolder, id), store, staging);

    // A damaged game there would be imported again as another one.
    private bool IsOwnFolder(string path) => Directory.Exists(path) && IsInside(path);

    private bool IsInside(string path)
    {
        string relative = Path.GetRelativePath(dataFolder, path);
        return !Path.IsPathRooted(relative) && relative.Split(Path.DirectorySeparatorChar)[0] is not "..";
    }

    private static IDisc? OpenDisc(string path) => Directory.Exists(path) ? GameCubeFolder.TryOpen(path) : GameCubeDisc.TryOpen(path);

    private static string GetFileName(string path) => Directory.Exists(path) ? new DirectoryInfo(path).Name : Path.GetFileName(path);

    // Windows can't look up a network share this way. Running out of space there fails the import instead.
    private static long GetFreeSpace(string folder) =>
        OperatingSystem.IsWindows() && folder.StartsWith(@"\\", StringComparison.Ordinal) ? long.MaxValue : new DriveInfo(folder).AvailableFreeSpace;
}
