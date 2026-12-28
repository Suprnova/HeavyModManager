using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Discs.GameCube;
using HeavyModManager.Core.Emulators;
using HeavyModManager.Core.Storage;
using System.ComponentModel;
using System.Diagnostics;

namespace HeavyModManager.Core.Launching;

/// <summary>
/// Prepares a game build and launches it in an emulator.
/// </summary>
public sealed class GameLauncher
{
    private readonly string dataFolder;
    private readonly ObjectStore store;
    private readonly BuildRepository builds;

    /// <summary>
    /// Creates a launcher for a data folder.
    /// </summary>
    /// <param name="dataFolder">The path of the data folder.</param>
    public GameLauncher(string dataFolder)
        : this(dataFolder, BuildRepository.DefaultImageBudget, GameCubeImageWriter.StandardImageSize)
    {
    }

    internal GameLauncher(string dataFolder, long imageBudget, long minimumImageSize)
    {
        this.dataFolder = Path.GetFullPath(dataFolder);
        store = new(this.dataFolder);
        builds = new(this.dataFolder, imageBudget, minimumImageSize);
    }

    /// <summary>
    /// Builds (or reuses) a playable copy of <paramref name="setup"/> and starts <paramref name="emulator"/> with it.
    /// </summary>
    /// <param name="setup">The game setup to launch.</param>
    /// <param name="emulator">The emulator to start.</param>
    /// <param name="progress">Told about build progress at most once per percent.</param>
    /// <param name="cancellationToken">Cancels preparing the launch.</param>
    /// <returns>The outcome of the launch attempt.</returns>
    /// <exception cref="ArgumentException">The emulator can't run the setup's platform.</exception>
    /// <exception cref="IOException">The build can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't accessible.</exception>
    public Task<LaunchResult> LaunchAsync(GameSetup setup, IEmulator emulator, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(emulator);
        if (!emulator.Supports(setup.Disc.Platform))
            throw new ArgumentException($"\"{emulator.Id}\" can't run {setup.Disc.Platform} games.", nameof(emulator));

        return Task.Run(() => LaunchCoreAsync(setup, emulator, progress, cancellationToken), cancellationToken);
    }

    private async Task<LaunchResult> LaunchCoreAsync(GameSetup setup, IEmulator emulator, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        using DataFolderLock dataLock = await DataFolderLock.AcquireAsync(dataFolder, cancellationToken).ConfigureAwait(false);

        BuildKind kind = emulator.GetBuildKind(setup);
        if (builds.IsInUse(setup.Manifest, kind))
            return new AlreadyRunning();

        if (!AllObjectsLookIntact(setup.Manifest))
            return new FilesMissing();

        if (await GetOrCreateBuildAsync(setup, kind, progress, cancellationToken).ConfigureAwait(false) is not { } build)
            return new AlreadyRunning();

        string? savesFolder = setup.HasOwnSaves ? Path.Combine(dataFolder, "saves", setup.Id, emulator.Id) : null;
        return emulator.Prepare(setup, build, savesFolder) switch
        {
            Refused(LaunchProblem problem) => new LaunchRefused(problem),
            Ready ready => Start(build, ready, savesFolder),
        };
    }

    private static LaunchResult Start(Build build, Ready ready, string? savesFolder)
    {
        if (savesFolder is not null)
            Directory.CreateDirectory(savesFolder);

        try
        {
            return new Launched(WaitAsync(build.Start(ready.StartInfo)), ready.Warnings);
        }
        catch (Win32Exception exception)
        {
            Log.Error($"Couldn't start \"{ready.StartInfo.FileName}\".", exception);
            return new LaunchRefused(LaunchProblem.EmulatorNotStarted);
        }
    }

    private static async Task WaitAsync(Process process)
    {
        using (process)
            await process.WaitForExitAsync().ConfigureAwait(false);
    }

    private bool AllObjectsLookIntact(Manifest manifest)
    {
        foreach (ManifestEntry entry in manifest.Entries.Values.Distinct())
        {
            FileInfo file = new(store.GetPath(entry.Hash));
            if (!file.Exists || !ObjectStore.LooksIntact(file, entry))
                return false;
        }

        return true;
    }

    // Returns null if the image can't be written and the folder build used instead is already running.
    private async Task<Build?> GetOrCreateBuildAsync(GameSetup setup, BuildKind kind, IProgress<FileProgress>? progress, CancellationToken cancellationToken)
    {
        if (kind is BuildKind.OriginalImage)
        {
            try
            {
                return await builds.GetOrCreateAsync(setup.Manifest, kind, progress, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidDataException exception)
            {
                // Folder builds always have achievements turned off, so falling back is safe.
                Log.Warn($"Couldn't write an original-layout image for \"{setup.Id}\"; using a folder build instead.", exception);
                if (builds.IsInUse(setup.Manifest, BuildKind.Folder))
                    return null;
            }
        }

        return await builds.GetOrCreateAsync(setup.Manifest, BuildKind.Folder, progress, cancellationToken).ConfigureAwait(false);
    }
}
