using System.Text.Json.Serialization;

namespace HeavyModManager.Core.Settings;

/// <summary>
/// What the app remembers between runs.
/// </summary>
public sealed record AppSettings
{
    /// <summary>
    /// The full path of the data folder, or <see langword="null"/> if the player hasn't chosen one yet.
    /// </summary>
    public string? DataFolder { get; init; }

    /// <summary>
    /// The full path of Dolphin's executable, or <see langword="null"/> if the player hasn't chosen it yet.
    /// </summary>
    public string? DolphinPath { get; init; }

    /// <summary>
    /// Whether Dolphin's main window opens with a game, instead of only the game.
    /// </summary>
    public bool ShowsDolphinWindow { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
