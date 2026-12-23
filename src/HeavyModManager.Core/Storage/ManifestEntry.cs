using System.Text.Json.Serialization;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// A file listed in a <see cref="Manifest"/>.
/// </summary>
/// <param name="Hash">The hash of the file's contents, which names its object in the store.</param>
/// <param name="Size">The file's size in bytes.</param>
[method: JsonConstructor]
public readonly record struct ManifestEntry(ContentHash Hash, long Size);
