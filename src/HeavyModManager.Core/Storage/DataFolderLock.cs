using HeavyModManager.Core.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// The right to change the data folder, which only one holder can have at a time, across every running copy of the app.
/// </summary>
/// <remarks>
/// Dispose the lock to release it. The operating system releases it if the process crashes.
/// </remarks>
public sealed class DataFolderLock : IDisposable
{
    private static readonly TimeSpan retryInterval = TimeSpan.FromMilliseconds(250);

    private readonly SafeFileHandle file;

    private DataFolderLock(SafeFileHandle file) => this.file = file;

    /// <summary>
    /// Takes the lock if it's free.
    /// </summary>
    /// <param name="dataFolder">The data folder to lock.</param>
    /// <returns>The lock, or <see langword="null"/> if it's already held.</returns>
    /// <exception cref="IOException">The lock file can't be opened for a reason other than the lock being held.</exception>
    /// <exception cref="UnauthorizedAccessException">The data folder isn't writable.</exception>
    public static DataFolderLock? TryAcquire(string dataFolder)
    {
        string path = GetPath(dataFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            return new(File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException exception) when (IsHeld(exception))
        {
            return null;
        }
    }

    /// <summary>
    /// Takes the lock, waiting until it's free.
    /// </summary>
    /// <param name="dataFolder">The data folder to lock.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The lock.</returns>
    /// <inheritdoc cref="TryAcquire(string)" path="/exception"/>
    public static async Task<DataFolderLock> AcquireAsync(string dataFolder, CancellationToken cancellationToken = default)
    {
        DataFolderLock? acquired;
        bool isWaiting = false;
        while ((acquired = TryAcquire(dataFolder)) is null)
        {
            if (!isWaiting)
                Log.Info($"Waiting for another change to \"{dataFolder}\" to finish.");

            isWaiting = true;
            await Task.Delay(retryInterval, cancellationToken).ConfigureAwait(false);
        }

        return acquired;
    }

    /// <summary>
    /// Releases the lock.
    /// </summary>
    public void Dispose() => file.Dispose();

    /// <summary>
    /// Checks whether a folder has ever been changed as a data folder. The lock file stays after the lock is released.
    /// </summary>
    internal static bool HasBeenUsed(string dataFolder) => File.Exists(GetPath(dataFolder));

    /// <summary>
    /// Deletes the lock file, so that the folder doesn't count as a data folder any more. Only after releasing the lock.
    /// </summary>
    internal static void Delete(string dataFolder) => StagingFolder.TryDelete(GetPath(dataFolder));

    private static string GetPath(string dataFolder) => Path.Combine(dataFolder, "locks", "data.lock");

    // ERROR_SHARING_VIOLATION on Windows; EWOULDBLOCK elsewhere, which macOS numbers differently from Linux.
    private static bool IsHeld(IOException exception) =>
        exception.HResult == (OperatingSystem.IsWindows() ? unchecked((int)0x80070020) : OperatingSystem.IsMacOS() ? 35 : 11);
}
