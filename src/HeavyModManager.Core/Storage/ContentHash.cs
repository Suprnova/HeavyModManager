using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HeavyModManager.Core.Storage;

/// <summary>
/// The SHA-256 hash of a file's contents, which names the file in the object store.
/// </summary>
[JsonConverter(typeof(ContentHashJsonConverter))]
public readonly record struct ContentHash
{
    private const int HexLength = SHA256.HashSizeInBytes * 2;

    private readonly UInt128 upper;
    private readonly UInt128 lower;

    /// <summary>
    /// Creates a hash from its raw bytes.
    /// </summary>
    /// <param name="bytes">The 32 bytes of a SHA-256 hash.</param>
    /// <exception cref="ArgumentException"><paramref name="bytes"/> isn't 32 bytes long.</exception>
    public ContentHash(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != SHA256.HashSizeInBytes)
            throw new ArgumentException($"A SHA-256 hash is {SHA256.HashSizeInBytes} bytes long, not {bytes.Length}.", nameof(bytes));

        upper = BinaryPrimitives.ReadUInt128BigEndian(bytes);
        lower = BinaryPrimitives.ReadUInt128BigEndian(bytes[(SHA256.HashSizeInBytes / 2)..]);
    }

    private ContentHash(UInt128 upper, UInt128 lower)
    {
        this.upper = upper;
        this.lower = lower;
    }

    /// <summary>
    /// Reads a hash written as 64 hexadecimal digits, in either case.
    /// </summary>
    /// <param name="text">The text to read.</param>
    /// <param name="hash">The hash, or <see langword="default"/> if <paramref name="text"/> isn't one.</param>
    /// <returns><see langword="true"/> if <paramref name="text"/> is a hash; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, out ContentHash hash)
    {
        if (text?.Length is HexLength
            && UInt128.TryParse(text.AsSpan(0, HexLength / 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out UInt128 upper)
            && UInt128.TryParse(text.AsSpan(HexLength / 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out UInt128 lower))
        {
            hash = new(upper, lower);
            return true;
        }

        hash = default;
        return false;
    }

    /// <summary>
    /// Turns the hash into one of a number of evenly spread values.
    /// </summary>
    internal int ToBucket(int count) => (int)(lower % (UInt128)count);

    /// <summary>
    /// Writes the hash as 64 lower-case hexadecimal digits.
    /// </summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{upper:x32}{lower:x32}");
}

/// <summary>
/// Stores a <see cref="ContentHash"/> as a string of hexadecimal digits.
/// </summary>
internal sealed class ContentHashJsonConverter : JsonConverter<ContentHash>
{
    /// <inheritdoc/>
    public override ContentHash Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ContentHash.TryParse(reader.GetString(), out ContentHash hash) ? hash : throw new JsonException("The value isn't a SHA-256 hash.");

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ContentHash value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}
