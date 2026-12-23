using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// An immutable list of the files that make up a base, a mod, or a build, and the objects that hold their contents.
/// </summary>
[JsonConverter(typeof(ManifestJsonConverter))]
public sealed class Manifest
{
    /// <summary>
    /// Creates a manifest, checking every path.
    /// </summary>
    /// <param name="entries">The files by path, in any order.</param>
    /// <exception cref="InvalidDataException">
    /// A path isn't a valid <see cref="PortablePath"/>, two paths differ only by case, a path is both a file and a folder, or a size is negative.
    /// </exception>
    public Manifest(IEnumerable<KeyValuePair<string, ManifestEntry>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        SortedDictionary<string, ManifestEntry> sorted = [with(StringComparer.OrdinalIgnoreCase)];
        foreach ((string path, ManifestEntry entry) in entries)
        {
            if (!PortablePath.IsValid(path))
                throw new InvalidDataException($"\"{path}\" isn't a path that can be stored on every platform.");
            if (entry.Size < 0)
                throw new InvalidDataException($"\"{path}\" has a negative size.");
            if (!sorted.TryAdd(path, entry))
                throw new InvalidDataException($"\"{path}\" is listed more than once, ignoring case.");
        }

        if (sorted.Keys.SelectMany(ParentFolders).FirstOrDefault(sorted.ContainsKey) is { } conflict)
            throw new InvalidDataException($"\"{conflict}\" is both a file and a folder.");

        Entries = sorted.AsReadOnly();
        Identity = ComputeIdentity(sorted);
    }

    /// <summary>
    /// Gets the files by path, sorted by path.
    /// </summary>
    /// <remarks>
    /// Paths use <c>/</c> and keep their original case, but are looked up and sorted ignoring case.
    /// </remarks>
    public IReadOnlyDictionary<string, ManifestEntry> Entries { get; }

    /// <summary>
    /// Gets a hash of the whole list, which is equal for two manifests with the same files at the same paths, ignoring case.
    /// </summary>
    public ContentHash Identity { get; }

    private static IEnumerable<string> ParentFolders(string path)
    {
        for (int i = 0; i < path.Length; i++)
        {
            if (path[i] is '/')
                yield return path[..i];
        }
    }

    // Base IDs and build keys depend on this format, so it can never change.
    private static ContentHash ComputeIdentity(SortedDictionary<string, ManifestEntry> entries)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach ((string path, ManifestEntry entry) in entries)
        {
            string line = string.Create(CultureInfo.InvariantCulture, $"{path.ToUpperInvariant()}\t{entry.Hash}\t{entry.Size}\n");
            hash.AppendData(Encoding.UTF8.GetBytes(line));
        }

        return new(hash.GetHashAndReset());
    }
}

/// <summary>
/// Stores a <see cref="Manifest"/> as an object that maps each path to its <see cref="ManifestEntry"/>.
/// </summary>
internal sealed class ManifestJsonConverter : JsonConverter<Manifest>
{
    /// <inheritdoc/>
    public override Manifest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        try
        {
            return new(JsonSerializer.Deserialize(ref reader, ManifestJsonContext.Default.IReadOnlyDictionaryStringManifestEntry)!);
        }
        catch (InvalidDataException exception)
        {
            throw new JsonException(exception.Message, exception);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Manifest value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Entries, ManifestJsonContext.Default.IReadOnlyDictionaryStringManifestEntry);
}

[JsonSourceGenerationOptions(
    AllowDuplicateProperties = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(Manifest))]
[JsonSerializable(typeof(IReadOnlyDictionary<string, ManifestEntry>))]
internal sealed partial class ManifestJsonContext : JsonSerializerContext;
