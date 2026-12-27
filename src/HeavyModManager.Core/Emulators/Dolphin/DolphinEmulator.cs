using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Games;
using System.Diagnostics;

namespace HeavyModManager.Core.Emulators.Dolphin;

/// <summary>
/// Launches GameCube games with Dolphin.
/// </summary>
/// <remarks>
/// Save states can't be kept apart: Dolphin names them by game ID, and loading one also restores the save folder it was made with.
/// A separate game ID would fix it, but lose the player's settings and texture packs, so we accept it.
/// </remarks>
public sealed class DolphinEmulator : IEmulator
{
    private const string RetroAchievementsFile = "RetroAchievements.ini";
    private const string GameSettingsFolder = "GameSettings";

    private readonly string executable;
    private readonly string? userFolder;
    private readonly DolphinPaths paths;

    /// <summary>
    /// Creates an emulator for a Dolphin executable.
    /// </summary>
    /// <param name="executable">The path of the Dolphin executable.</param>
    /// <param name="userFolder">An explicit user folder to pass with <c>-u</c>, or <see langword="null"/> to use Dolphin's default.</param>
    public DolphinEmulator(string executable, string? userFolder = null)
        : this(executable, userFolder, DolphinPaths.Resolve(executable, userFolder))
    {
    }

    internal DolphinEmulator(string executable, string? userFolder, DolphinEnvironment environment)
        : this(executable, userFolder, DolphinPaths.Resolve(executable, userFolder, environment))
    {
    }

    private DolphinEmulator(string executable, string? userFolder, DolphinPaths paths)
    {
        this.executable = executable;
        this.userFolder = userFolder;
        this.paths = paths;
    }

    /// <summary>
    /// Finds the executable of the Dolphin that the player chose. On macOS that's an app bundle, which is a folder.
    /// </summary>
    /// <param name="chosen">The path of the executable or the bundle.</param>
    /// <returns>The path of the executable.</returns>
    public static string FindExecutable(string chosen)
    {
        string path = Path.TrimEndingDirectorySeparator(chosen);
        return path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? Path.Combine(path, "Contents", "MacOS", "Dolphin") : path;
    }

    /// <summary>
    /// Gets whether Dolphin's main window opens too, with all of its settings. It then stays open after the game stops.
    /// </summary>
    /// <remarks>
    /// The options for the launch last until Dolphin closes, so any other game started from that window uses this one's saves.
    /// </remarks>
    public bool ShowsMainWindow { get; init; }

    /// <inheritdoc/>
    public string Id => "dolphin";

    /// <inheritdoc/>
    public bool Supports(Platform platform) => platform is Platform.GameCube;

    /// <inheritdoc/>
    public BuildKind GetBuildKind(GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);

        // The player can turn achievements on in the main window. Dolphin only remembers that if the command line doesn't set it, which an image doesn't need.
        bool canEnableAchievements = ShowsMainWindow && setup.HasAchievements;
        return setup.IsOriginalDisc && (canEnableAchievements || AreAchievementsEnabled()) ? BuildKind.OriginalImage : BuildKind.Folder;
    }

    /// <inheritdoc/>
    public PrepareResult Prepare(GameSetup setup, Build build, string? savesFolder)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(build);

        if (setup.HasOwnSaves && savesFolder is not null && savesFolder.Contains('=', StringComparison.Ordinal))
            return new Refused(LaunchProblem.UnsupportedSavesPath);

        if (!File.Exists(executable))
            return new Refused(LaunchProblem.EmulatorMissing);

        ProcessStartInfo startInfo = new(executable) { UseShellExecute = false };
        if (!ShowsMainWindow)
            startInfo.ArgumentList.Add("-b");
        if (userFolder is not null)
        {
            startInfo.ArgumentList.Add("-u");
            startInfo.ArgumentList.Add(userFolder);
        }

        // RetroAchievements could take a folder for another game, so this can't depend on the setting.
        if (build.Kind is BuildKind.Folder)
        {
            startInfo.ArgumentList.Add("-C");
            startInfo.ArgumentList.Add("Achievements.Achievements.Enabled=False");
        }

        List<LaunchWarning> warnings = [];
        if (setup.HasOwnSaves && savesFolder is not null)
        {
            startInfo.ArgumentList.Add("-C");
            startInfo.ArgumentList.Add("Dolphin.Core.SlotA=8");
            startInfo.ArgumentList.Add("-C");
            startInfo.ArgumentList.Add($"Dolphin.Core.GCIFolderAPathOverride={savesFolder}");

            if (HasSaveOverrideInGameSettings(setup.Disc))
                warnings.Add(LaunchWarning.SavesNotSeparate);
        }

        startInfo.ArgumentList.Add("-e");
        startInfo.ArgumentList.Add(build.LaunchPath);
        return new Ready(startInfo, warnings);
    }

    private bool AreAchievementsEnabled()
    {
        IniFile ini = IniFile.Read(Path.Combine(paths.ConfigFolder, RetroAchievementsFile));
        return string.Equals(ini.Get("Achievements", "Enabled"), "True", StringComparison.OrdinalIgnoreCase);
    }

    private bool HasSaveOverrideInGameSettings(DiscId disc)
    {
        string settingsFolder = Path.Combine(paths.UserFolder, GameSettingsFolder);
        string id = disc.RawId;
        string[] candidates =
        [
            $"{id[..1]}.ini",
            $"{id[..3]}.ini",
            $"{id}.ini",
            $"{id}r{disc.Revision}.ini",
        ];

        foreach (string name in candidates)
        {
            IniFile ini = IniFile.Read(Path.Combine(settingsFolder, name));
            if (HasSaveKey(ini, "Core") || HasSaveKey(ini, "Dolphin.Core"))
                return true;
        }

        return false;
    }

    private static bool HasSaveKey(IniFile ini, string section) =>
        ini.Contains(section, "SlotA") || ini.Contains(section, "GCIFolderAPathOverride");
}
