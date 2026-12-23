using Microsoft.Win32.SafeHandles;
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
/// Reading needs no lock. Hold a <see cref="DataFolderLock"/> while adding objects, and add them one at a time.
/// </remarks>
/// <param name="dataFolder">The data folder that holds the store.</param>
public sealed class ObjectStore(string dataFolder)
{
    private const int BufferSize = 81920;

    // Any other time on an object, or on a link to one, means something else wrote the file.
    private static readonly DateTime modifiedTime = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string objectsFolder = Path.Combine(dataFolder, "objects");
    private readonly StagingFolder staging = new(dataFolder);

    /// <summary>
    /// Stores a file's contents, unless the store already has them.
    /// </summary>
    /// <remarks>
    /// The object appears only once it's complete and on disk, so a failed or cancelled call never leaves a damaged one.
    /// </remarks>
    /// <param name="contents">The contents to store, read from the current position to the end.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The hash that names the object, and its size.</returns>
    public async Task<ManifestEntry> AddAsync(Stream contents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contents);

        string stagedPath = staging.GetNewPath();
        try
        {
            ManifestEntry entry;
            using (SafeFileHandle staged = File.OpenHandle(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, FileOptions.Asynchronous))
            {
                entry = await WriteAsync(contents, staged, cancellationToken).ConfigureAwait(false);
                if (Contains(entry.Hash))
                    return entry;

                RandomAccess.FlushToDisk(staged);
            }

            string path = GetPath(entry.Hash);
            Protect(stagedPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Move(stagedPath, path);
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
    /// Opens an object for reading.
    /// </summary>
    /// <param name="hash">The hash that names the object.</param>
    /// <returns>A read-only stream over the object's contents.</returns>
    /// <exception cref="IOException">The object doesn't exist or can't be read.</exception>
    public FileStream OpenRead(ContentHash hash) =>
        new(GetPath(hash), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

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
        if (!Directory.Exists(objectsFolder))
            return;

        foreach (string folder in Directory.GetDirectories(objectsFolder))
        {
            foreach (string file in Directory.GetFiles(folder))
            {
                if (ContentHash.TryParse(Path.GetFileName(folder) + Path.GetFileName(file), out ContentHash hash) && !needed.Contains(hash))
                    StagingFolder.TryDelete(file);
            }
        }
    }

    private static async Task<ManifestEntry> WriteAsync(Stream contents, SafeFileHandle file, CancellationToken cancellationToken)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        byte[] buffer = new byte[BufferSize];
        long size = 0;
        int read;
        while ((read = await contents.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            await RandomAccess.WriteAsync(file, buffer.AsMemory(0, read), size, cancellationToken).ConfigureAwait(false);
            size += read;
        }

        return new(new(hash.GetHashAndReset()), size);
    }

    /// <summary>
    /// Checks whether a file has the modified time that every object has. If it doesn't, something else wrote it.
    /// </summary>
    internal static bool HasObjectTime(FileInfo file) => file.LastWriteTimeUtc == modifiedTime;

    /// <summary>
    /// Gives a file the modified time that every object has.
    /// </summary>
    internal static void SetObjectTime(string path) => File.SetLastWriteTimeUtc(path, modifiedTime);

    /// <summary>
    /// Gives a file an object's modified time, and protects it from edits.
    /// </summary>
    internal static void Protect(string path)
    {
        SetObjectTime(path);

        if (OperatingSystem.IsWindows())
            DenyWriting(new(path));
        else
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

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
