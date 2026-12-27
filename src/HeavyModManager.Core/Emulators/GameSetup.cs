using HeavyModManager.Core.Bases;
using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;

namespace HeavyModManager.Core.Emulators;

/// <summary>
/// A game configuration to launch in an emulator.
/// </summary>
public sealed record GameSetup
{
    /// <summary>
    /// Creates a game setup.
    /// </summary>
    /// <param name="id">Names the setup's saves folder; must satisfy the same rules as a base ID.</param>
    /// <param name="disc">What the disc's header says it is.</param>
    /// <param name="manifest">The game's files.</param>
    /// <param name="isOriginalDisc">Whether nothing was added or changed and the files are known to be those of a disc.</param>
    /// <param name="hasOwnSaves">Whether the setup uses its own saves folder instead of the emulator's.</param>
    public GameSetup(string id, DiscId disc, Manifest manifest, bool isOriginalDisc, bool hasOwnSaves)
    {
        BaseRepository.ThrowIfNotAName(id);
        ArgumentNullException.ThrowIfNull(manifest);

        Id = id;
        Disc = disc;
        Manifest = manifest;
        IsOriginalDisc = isOriginalDisc;
        HasOwnSaves = hasOwnSaves;
    }

    /// <summary>Gets the ID that names the setup's saves folder.</summary>
    public string Id { get; init; }

    /// <summary>Gets what the disc's header says it is.</summary>
    public DiscId Disc { get; init; }

    /// <summary>Gets the game's files.</summary>
    public Manifest Manifest { get; init; }

    /// <summary>Gets whether nothing was added or changed and the files are known to be those of a disc.</summary>
    public bool IsOriginalDisc { get; init; }

    /// <summary>Gets whether the setup uses its own saves folder instead of the emulator's.</summary>
    public bool HasOwnSaves { get; init; }

    /// <summary>Gets whether RetroAchievements is known to have achievements for exactly this disc.</summary>
    public bool HasAchievements { get; init; }

    /// <summary>
    /// Creates a setup for a base without add-ons. Official discs use the emulator's own saves, so the player's existing ones are there.
    /// </summary>
    /// <param name="value">The base.</param>
    /// <returns>The setup.</returns>
    public static GameSetup FromBase(Base value)
    {
        ArgumentNullException.ThrowIfNull(value);

        // The files of a known disc are proven to be unedited, even if they came from an extracted folder.
        bool isOfficial = value.IsOfficialRelease();
        bool hasAchievements = value.HasAchievements();
        return new(value.Id, value.Disc, value.Manifest, isOriginalDisc: value.IsFromImage || isOfficial || hasAchievements, hasOwnSaves: !isOfficial)
        {
            HasAchievements = hasAchievements,
        };
    }
}
