using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Storage;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace HeavyModManager.Core.Builds;

/// <summary>
/// A game in the data folder that an emulator can start.
/// </summary>
/// <param name="key">The hash that names the build's folder and lock file.</param>
/// <param name="kind">How the build is laid out.</param>
/// <param name="folder">The full path of the build's folder.</param>
/// <param name="launchPath">The full path of the file that the emulator starts.</param>
/// <param name="lockPath">The full path of the build's lock file.</param>
public sealed class Build(ContentHash key, BuildKind kind, string folder, string launchPath, string lockPath)
{
    /// <summary>
    /// Gets the hash that names the build's folder and lock file.
    /// </summary>
    public ContentHash Key { get; } = key;

    /// <summary>
    /// Gets how the build is laid out.
    /// </summary>
    public BuildKind Kind { get; } = kind;

    /// <summary>
    /// Gets the full path of the build's folder.
    /// </summary>
    public string Folder { get; } = folder;

    /// <summary>
    /// Gets the full path of the file that the emulator starts.
    /// </summary>
    public string LaunchPath { get; } = launchPath;

    /// <summary>
    /// Checks whether an emulator is running the build, even if another copy of the app started it, or one that was closed since.
    /// </summary>
    public bool IsInUse => IsRunning(lockPath);

    /// <summary>
    /// Starts an emulator with the build, and records that it's running and when it was launched. Hold the <see cref="DataFolderLock"/> during it.
    /// </summary>
    /// <param name="startInfo">How to start the emulator.</param>
    /// <returns>The emulator's process.</returns>
    /// <exception cref="Win32Exception">The emulator can't be started.</exception>
    /// <exception cref="IOException">The lock file can't be written, so the emulator wasn't started.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't writable, so the emulator wasn't started.</exception>
    internal Process Start(ProcessStartInfo startInfo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
        // Writing to a link would change the file it leads to.
        File.Delete(lockPath);
        using StreamWriter record = new(lockPath);
        Process process = Process.Start(startInfo) ?? throw new Win32Exception($"\"{startInfo.FileName}\" didn't start a process.");
        try
        {
            record.Write(string.Create(CultureInfo.InvariantCulture, $"{process.Id} {process.StartTime.ToUniversalTime():O}"));
        }
        catch (InvalidOperationException exception)
        {
            Log.Warn($"\"{startInfo.FileName}\" exited as soon as it started.", exception);
        }

        return process;
    }

    /// <summary>
    /// Checks whether the emulator that a lock file names is still running.
    /// </summary>
    internal static bool IsRunning(string lockPath)
    {
        if (!File.Exists(lockPath)
            || File.ReadAllText(lockPath).Split(' ') is not [var id, var time]
            || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int processId)
            || processId is 0
            || !DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime startTime)
            || !Process.TryGetProcessById(processId, out Process? process))
        {
            return false;
        }

        using (process)
        {
            try
            {
                // Process IDs are used again. Linux works the time out from the clock, so it can shift a little.
                return !process.HasExited && (process.StartTime.ToUniversalTime() - startTime).Duration() < TimeSpan.FromSeconds(2);
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
            {
                Log.Info($"Process {processId} isn't the emulator that was started: {exception.Message}");
                return false;
            }
        }
    }
}
