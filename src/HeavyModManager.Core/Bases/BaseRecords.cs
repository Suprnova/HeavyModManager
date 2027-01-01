using HeavyModManager.Core.Diagnostics;
using HeavyModManager.Core.Storage;
using System.Text.Json;

namespace HeavyModManager.Core.Bases;

/// <summary>
/// The JSON files that say which bases there are, one for each.
/// </summary>
internal sealed class BaseRecords(string dataFolder, StagingFolder staging)
{
    private readonly string folder = Path.Combine(dataFolder, "manifests", "bases");

    /// <summary>
    /// Whether the folder for records is there. It's made with the first record.
    /// </summary>
    public bool Exist => Directory.Exists(folder);

    /// <summary>
    /// Lists the names of the records, which aren't always IDs. Files that <see cref="IsName"/> doesn't accept are skipped.
    /// </summary>
    public IEnumerable<string> FindIds()
    {
        if (!Exist)
            yield break;

        foreach (string file in Directory.GetFiles(folder, "*.json"))
        {
            string id = Path.GetFileNameWithoutExtension(file);
            if (IsName(id))
                yield return id;
            else
                Log.Warn($"\"{file}\" was skipped, because \"{id}\" can't be the name of a record.");
        }
    }

    /// <summary>
    /// Checks whether text can be the name of a record, and of the folders that belong to it.
    /// </summary>
    public static bool IsName(string text) => !text.Contains('/', StringComparison.Ordinal) && PortablePath.IsValid(text);

    /// <summary>
    /// Reads a record like <see cref="Read"/>, but reports a file that can't be opened as <see cref="UnreadableBaseReason.ReadFailed"/>.
    /// </summary>
    public (Base? Base, UnreadableBaseReason? Reason) TryRead(string id)
    {
        try
        {
            return Read(id);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't open the record of base {id}.", exception);
            return (null, UnreadableBaseReason.ReadFailed);
        }
    }

    /// <summary>
    /// Reads a record.
    /// </summary>
    /// <returns>The base, or why there isn't one.</returns>
    public (Base? Base, UnreadableBaseReason? Reason) Read(string id)
    {
        string path = GetPath(id);
        if (!File.Exists(path))
            return (null, UnreadableBaseReason.Missing);

        // Listing doesn't take the lock, so it mustn't stop another process from replacing or deleting the record.
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            if (JsonSerializer.Deserialize(file, BaseJsonContext.Default.BaseRecordVersion) is { FormatVersion: > BaseRecord.CurrentFormatVersion })
                return (null, UnreadableBaseReason.NewerFormat);

            file.Position = 0;
            BaseRecord? record = JsonSerializer.Deserialize(file, BaseJsonContext.Default.BaseRecord);
            if (record is { FormatVersion: BaseRecord.CurrentFormatVersion } && record.Base.Id == id && Base.IsId(id))
                return (record.Base, null);

            Log.Warn($"The record of base {id} is damaged: it has format {record?.FormatVersion} and is for base {record?.Base.Id}.");
            return (null, UnreadableBaseReason.Damaged);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            Log.Warn($"The record of base {id} is damaged.", exception);
            return (null, UnreadableBaseReason.Damaged);
        }
    }

    /// <summary>
    /// Writes or replaces a record. If this fails, the previous one stays.
    /// </summary>
    public void Write(Base value)
    {
        string stagedPath = staging.GetNewPath();
        try
        {
            using (FileStream staged = new(stagedPath, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(staged, new(BaseRecord.CurrentFormatVersion, value), BaseJsonContext.Default.BaseRecord);
                staged.Flush(flushToDisk: true);
            }

            Directory.CreateDirectory(folder);
            File.Move(stagedPath, GetPath(value.Id), overwrite: true);
        }
        finally
        {
            File.Delete(stagedPath);
        }
    }

    /// <summary>
    /// Deletes a record, if there is one.
    /// </summary>
    public void Delete(string id)
    {
        if (File.Exists(GetPath(id)))
            File.Delete(GetPath(id));
    }

    private string GetPath(string id) => Path.Combine(folder, $"{id}.json");
}
