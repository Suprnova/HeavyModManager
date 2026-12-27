using HeavyModManager.Core.Games;
using HeavyModManager.Core.Storage;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HeavyModManager.Core.Bases;

/// <summary>
/// A complete game that mods can be applied to.
/// </summary>
/// <param name="Id">The ID, which is the same for the same files on every machine, such as <c>bfbb-gc-usa-3f9a12cd</c>.</param>
/// <param name="Name">The name shown to the player.</param>
/// <param name="Disc">What the disc's header says it is.</param>
/// <param name="Manifest">The game's files.</param>
/// <param name="FileName">The name of the image or folder it was imported from, or <see langword="null"/> if that isn't known.</param>
/// <param name="IsFromImage">Whether an image of the disc had exactly these files. Those of an extracted folder could have been edited, which can't be noticed.</param>
public sealed partial record Base(string Id, string Name, DiscId Disc, Manifest Manifest, string? FileName = null, bool IsFromImage = false)
{
    [GeneratedRegex("^[a-z0-9]+-[a-z0-9]+-[a-z]+-[0-9a-f]{8}$")]
    private static partial Regex IdPattern { get; }

    /// <summary>
    /// Checks whether text looks like a base's ID.
    /// </summary>
    internal static bool IsId(string text) => IdPattern.IsMatch(text);

    /// <summary>
    /// Checks whether this is an official disc, and not a mod or a changed copy.
    /// </summary>
    /// <returns><see langword="true"/> if all of its files match a known release.</returns>
    public bool IsOfficialRelease() => KnownReleases.Contains(Manifest);

    /// <summary>
    /// Checks whether RetroAchievements has published achievements for the game.
    /// </summary>
    /// <returns><see langword="true"/> if all of its files match a supported disc.</returns>
    public bool HasAchievements() => KnownAchievements.Contains(Manifest);

    /// <summary>
    /// Creates a base, working out its ID from its files.
    /// </summary>
    /// <param name="name">The name shown to the player.</param>
    /// <param name="disc">What the disc's header says it is.</param>
    /// <param name="manifest">The game's files.</param>
    /// <param name="fileName">The name of the image or folder it's imported from.</param>
    /// <param name="isFromImage">Whether an image of the disc had exactly these files.</param>
    /// <returns>The base.</returns>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "IDs are lower case.")]
    internal static Base Create(string name, DiscId disc, Manifest manifest, string? fileName = null, bool isFromImage = false)
    {
        string platform = disc.Platform switch
        {
            Platform.GameCube => "gc",
            Platform.PlayStation2 => "ps2",
            Platform.Xbox => "xbox",
            _ => throw new ArgumentException("A base needs a known platform.", nameof(disc)),
        };

        return new($"{disc.Game}-{platform}-{disc.Region}-{manifest.Identity.ToString()[..8]}".ToLowerInvariant(), name, disc, manifest, fileName, isFromImage);
    }
}

/// <summary>
/// The contents of a base's JSON file.
/// </summary>
internal sealed record BaseRecord(int FormatVersion, Base Base)
{
    public const int CurrentFormatVersion = 1;
}

/// <summary>
/// The part of a base's JSON file that every format has.
/// </summary>
internal sealed record BaseRecordVersion(int FormatVersion);

[JsonSourceGenerationOptions(
    AllowDuplicateProperties = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(BaseRecord))]
[JsonSerializable(typeof(BaseRecordVersion))]
internal sealed partial class BaseJsonContext : JsonSerializerContext;
