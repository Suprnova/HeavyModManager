using System.Diagnostics;

namespace HeavyModManager.Core.Emulators;

/// <summary>
/// A warning reported when preparing a game launch that doesn't stop the launch.
/// </summary>
public enum LaunchWarning
{
    /// <summary>The emulator's own settings may override the separate saves folder.</summary>
    SavesNotSeparate,
}

/// <summary>
/// Why a game launch was refused.
/// </summary>
public enum LaunchProblem
{
    /// <summary>The emulator's executable wasn't found.</summary>
    EmulatorMissing,

    /// <summary>The operating system didn't start the emulator, for example because it's blocked. The log says why.</summary>
    EmulatorNotStarted,

    /// <summary>The saves folder path isn't supported by the emulator.</summary>
    UnsupportedSavesPath,
}

/// <summary>
/// The outcome of <see cref="IEmulator.Prepare"/>.
/// </summary>
public closed record PrepareResult;

/// <summary>The emulator is ready to start.</summary>
/// <param name="StartInfo">How to start the emulator process.</param>
/// <param name="Warnings">Non-blocking warnings about the launch.</param>
public sealed record Ready(ProcessStartInfo StartInfo, IReadOnlyList<LaunchWarning> Warnings) : PrepareResult;

/// <summary>The launch was refused.</summary>
/// <param name="Problem">Why it was refused.</param>
public sealed record Refused(LaunchProblem Problem) : PrepareResult;
