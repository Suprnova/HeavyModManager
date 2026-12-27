using HeavyModManager.Core.Emulators;

namespace HeavyModManager.Core.Launching;

/// <summary>
/// The outcome of <see cref="GameLauncher.LaunchAsync"/>.
/// </summary>
public closed record LaunchResult;

/// <summary>The game process was started.</summary>
/// <param name="Exited">Completes when the emulator exits. The app doesn't have to keep running until then.</param>
/// <param name="Warnings">Non-blocking warnings from preparing the launch.</param>
public sealed record Launched(Task Exited, IReadOnlyList<LaunchWarning> Warnings) : LaunchResult;

/// <summary>One or more of the setup's stored objects are missing or look damaged.</summary>
public sealed record FilesMissing : LaunchResult;

/// <summary>An emulator is already running the same build.</summary>
public sealed record AlreadyRunning : LaunchResult;

/// <summary>The emulator refused to launch or couldn't be started.</summary>
/// <param name="Problem">Why the launch was refused.</param>
public sealed record LaunchRefused(LaunchProblem Problem) : LaunchResult;
