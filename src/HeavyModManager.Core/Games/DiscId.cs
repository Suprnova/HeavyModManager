namespace HeavyModManager.Core.Games;

/// <summary>
/// What a disc's header says it is.
/// </summary>
/// <remarks>
/// A header can't tell a retail disc from a modded one that kept its ID.
/// </remarks>
/// <param name="Game">The game, or <see cref="Game.Unknown"/> if it isn't one that mods can target.</param>
/// <param name="Platform">The console the disc is for.</param>
/// <param name="Region">The region, or <see cref="Region.Unknown"/> if the header has an unfamiliar one.</param>
/// <param name="Revision">The disc's revision, starting at 0.</param>
/// <param name="RawId">The ID as the disc spells it, such as <c>GQPE78</c>. A GameCube disc's has six characters, each a capital letter or a digit.</param>
/// <exception cref="InvalidDataException">No GameCube disc can have <paramref name="RawId"/>.</exception>
public sealed record DiscId(Game Game, Platform Platform, Region Region, int Revision, string RawId)
{
    /// <summary>
    /// Gets the ID as the disc spells it, such as <c>GQPE78</c>. A GameCube disc's is safe to use in a file name.
    /// </summary>
    public string RawId { get; } = Platform is not Platform.GameCube || IsGameCubeId(RawId)
        ? RawId
        : throw new InvalidDataException($"\"{RawId}\" isn't the ID of a GameCube disc.");

    private static bool IsGameCubeId(string id) => id.Length is 6 && id.All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character));
}
