using HeavyModManager.Core.Builds;
using HeavyModManager.Core.Games;

namespace HeavyModManager.Core.Emulators;

/// <summary>
/// An emulator that can launch a built game.
/// </summary>
public interface IEmulator
{
    /// <summary>Gets a stable identifier used for folder names, such as <c>dolphin</c>.</summary>
    string Id { get; }

    /// <summary>Checks whether this emulator can run games for a platform.</summary>
    bool Supports(Platform platform);

    /// <summary>Determines which build layout to use for a game setup.</summary>
    BuildKind GetBuildKind(GameSetup setup);

    /// <summary>Prepares a process invocation for launching a build.</summary>
    /// <param name="setup">The game setup.</param>
    /// <param name="build">The build to start.</param>
    /// <param name="savesFolder">The separate saves folder, or <see langword="null"/> to use the emulator's own saves.</param>
    PrepareResult Prepare(GameSetup setup, Build build, string? savesFolder);
}
