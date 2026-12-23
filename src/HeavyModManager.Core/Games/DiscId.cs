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
/// <param name="RawId">The ID as the disc spells it, such as <c>GQPE78</c>.</param>
public sealed record DiscId(Game Game, Platform Platform, Region Region, int Revision, string RawId);
