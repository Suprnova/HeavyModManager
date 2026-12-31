using Microsoft.Win32.SafeHandles;
using System.Buffers;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// Stores the contents of game and mod files once each, named by their hash.
/// </summary>
/// <remarks>
/// Objects are protected from edits, because every base, mod and build that contains the same file shares one object.
/// Reading needs no lock. Hold a <see cref="DataFolderLock"/> while adding objects. Several can be added at the same time, but only through the same store.
/// </remarks>
/// <param name="dataFolder">The data folder that holds the store.</param>
public sealed class ObjectStore(string dataFolder)
{
    private const int BufferSize = 1024 * 1024;

    // FAT stores times in steps of two seconds.
    private const int TimeStep = 2;

    private static readonly DateTime appDate = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string objectsFolder = Path.Combine(dataFolder, "objects");
    private readonly StagingFolder staging = new(dataFolder);
    private readonly Lock placing = new();

    /// <summary>
    /// Stores a file's contents, unless the store already has them. An object that was changed is replaced.
    /// </summary>
    /// <remarks>
    /// The object appears only once it's complete and on disk, so a failed or cancelled call never leaves a damaged one.
    /// </remarks>
    /// <param name="contents">The contents to store, read from the current position to the end.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The hash that names the object, and its size.</returns>
    public Task<ManifestEntry> AddAsync(Stream contents, CancellationToken cancellationToken = default) =>
        AddAsync(contents, onRead: null, cancellationToken);

    /// <param name="contents">The contents to store, read from the current position to the end.</param>
    /// <param name="onRead">Told the size of each part that has been read.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <inheritdoc cref="AddAsync(Stream, CancellationToken)"/>
    internal async Task<ManifestEntry> AddAsync(Stream contents, Action<int>? onRead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contents);

        string stagedPath = staging.GetNewPath();
        try
        {
            ManifestEntry entry;
            using (SafeFileHandle staged = File.OpenHandle(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, FileOptions.Asynchronous))
            {
                entry = await HashAsync(contents, staged, onRead, cancellationToken).ConfigureAwait(false);
                if (HasIntact(entry))
                    return entry;

                RandomAccess.FlushToDisk(staged);
            }

            string path = GetPath(entry.Hash);
            Protect(stagedPath, entry.Hash);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            lock (placing)
            {
                // The same contents may have been added in the meantime, and Windows can refuse to replace a file that's being replaced.
                if (!HasIntact(entry))
                    File.Move(stagedPath, path, overwrite: true);
            }

            return entry;
        }
        finally
        {
            File.Delete(stagedPath);
        }
    }

    /// <summary>
    /// Checks whether the store has an object, without checking its contents.
    /// </summary>
    /// <param name="hash">The hash that names the object.</param>
    /// <returns><see langword="true"/> if the object exists; otherwise, <see langword="false"/>.</returns>
    public bool Contains(ContentHash hash) => File.Exists(GetPath(hash));

    /// <summary>
    /// Checks whether a file exists and has a certain size.
    /// </summary>
    internal static bool HasSize(string path, long size) => new FileInfo(path) is { Exists: true } file && file.Length == size;

    /// <summary>
    /// Opens an object for reading.
    /// </summary>
    /// <param name="hash">The hash that names the object.</param>
    /// <returns>A read-only stream over the object's contents.</returns>
    /// <exception cref="IOException">The object doesn't exist or can't be read.</exception>
    public FileStream OpenRead(ContentHash hash) =>
        new(GetPath(hash), new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan });

    /// <summary>
    /// Gets the path an object has, whether or not the store has it.
    /// </summary>
    /// <param name="hash">The hash that names the object.</param>
    /// <returns>The path of the object's file.</returns>
    public string GetPath(ContentHash hash)
    {
        string name = hash.ToString();
        return Path.Combine(objectsFolder, name[..2], name[2..]);
    }

    /// <summary>
    /// Deletes every object that isn't needed. Files that aren't named like objects are left alone.
    /// </summary>
    /// <param name="needed">The hashes of the objects to keep.</param>
    internal void Sweep(IReadOnlySet<ContentHash> needed)
    {
        foreach (string folder in LinkedFolder.FindOwnFolders(objectsFolder))
        {
            foreach (string file in Directory.GetFiles(folder))
            {
                if (ContentHash.TryParse(Path.GetFileName(folder) + Path.GetFileName(file), out ContentHash hash) && !needed.Contains(hash))
                    StagingFolder.TryDelete(file);
            }
        }
    }

    /// <summary>
    /// Works out what the entry of a file's contents is, without storing them.
    /// </summary>
    internal static Task<ManifestEntry> HashAsync(Stream contents, CancellationToken cancellationToken) =>
        HashAsync(contents, copy: null, onRead: null, cancellationToken);

    private static async Task<ManifestEntry> HashAsync(Stream contents, SafeFileHandle? copy, Action<int>? onRead, CancellationToken cancellationToken)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long size = 0;
            int read;
            while ((read = await contents.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                if (copy is not null)
                    await RandomAccess.WriteAsync(copy, buffer.AsMemory(0, read), size, cancellationToken).ConfigureAwait(false);

                size += read;
                onRead?.Invoke(read);
            }

            return new(new(hash.GetHashAndReset()), size);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Checks an object, and deletes it if its contents are wrong.
    /// </summary>
    /// <param name="entry">The object's hash and size.</param>
    /// <param name="isThorough">Whether to hash the object even if it looks intact.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns><see langword="true"/> if the store has the object, intact; otherwise, <see langword="false"/>.</returns>
    internal async Task<bool> CheckAsync(ManifestEntry entry, bool isThorough, CancellationToken cancellationToken)
    {
        FileInfo file = new(GetPath(entry.Hash));
        if (!file.Exists)
            return false;
        if (!isThorough && LooksIntact(file, entry))
            return true;

        if (!await HasContentsAsync(file.FullName, entry.Hash, cancellationToken).ConfigureAwait(false))
        {
            file.Delete();
            return false;
        }

        // Copying the data folder by hand loses the protection.
        Protect(file.FullName, entry.Hash);
        return true;
    }

    /// <summary>
    /// Checks whether a file is an object or a link to it, going by its size and modified time.
    /// </summary>
    internal static bool LooksIntact(FileInfo file, ManifestEntry entry) => file.Length == entry.Size && file.LastWriteTimeUtc == GetTime(entry.Hash);

    /// <summary>
    /// Checks a file's contents.
    /// </summary>
    internal static async Task<bool> HasContentsAsync(string path, ContentHash hash, CancellationToken cancellationToken)
    {
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return (await HashAsync(file, cancellationToken).ConfigureAwait(false)).Hash == hash;
    }

    /// <summary>
    /// Checks whether a file has the date that the app gives the files it writes. If it doesn't, something else wrote it.
    /// </summary>
    /// <remarks>
    /// A day either way is accepted, because FAT drives and some backup tools shift times when the time zone changes.
    /// </remarks>
    internal static bool HasAppDate(FileInfo file) => (file.LastWriteTimeUtc.Date - appDate).Duration() <= TimeSpan.FromDays(1);

    /// <summary>
    /// Gives a file the date that marks it as the app's own.
    /// </summary>
    internal static void SetAppDate(string path) => File.SetLastWriteTimeUtc(path, appDate.AddHours(12));

    /// <summary>
    /// Gives a file an object's modified time, and protects it from edits.
    /// </summary>
    internal static void Protect(string path, ContentHash hash)
    {
        File.SetLastWriteTimeUtc(path, GetTime(hash));

        if (OperatingSystem.IsWindows())
            DenyWriting(new(path));
        else
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    /// <summary>
    /// Checks whether the store has an object that looks intact, going by its size and modified time.
    /// </summary>
    internal bool HasIntact(ManifestEntry entry) => new FileInfo(GetPath(entry.Hash)) is { Exists: true } file && LooksIntact(file, entry);

    // The time depends on the contents, so a file that was swapped for another object of the same size is noticed.
    private static DateTime GetTime(ContentHash hash) => appDate.AddSeconds(hash.ToBucket((int)TimeSpan.SecondsPerDay / TimeStep) * TimeStep);

    // The read-only attribute would also stop players from deleting the file, and wouldn't stop a paste over it.
    [SupportedOSPlatform("windows")]
    private static void DenyWriting(FileInfo file)
    {
        FileSecurity security = file.GetAccessControl(AccessControlSections.Access);
        security.AddAccessRule(new(
            new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.WriteData | FileSystemRights.AppendData,
            AccessControlType.Deny));
        file.SetAccessControl(security);
    }
}
