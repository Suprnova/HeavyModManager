using HeavyModManager.Core.Storage;
using System.Collections.Frozen;

namespace HeavyModManager.Core.Bases;

/// <summary>
/// Recognises the games that RetroAchievements has published achievements for, by all of their files.
/// </summary>
internal static class KnownAchievements
{
    // The identities of the manifests of discs with published achievements. RetroAchievements also recognises some that have none, which don't belong here. The mods are its own patches, applied to an official disc.
    private static readonly FrozenSet<string> identities = FrozenSet.Create(
        StringComparer.Ordinal,
        // Scooby-Doo! Night of 100 Frights (USA) (Rev 1)
        "82dc4f14dc09049e95b975c315180ffd757636338b09c5e2569a05046eab6b1b",
        // Nickelodeon SpongeBob SquarePants - Battle for Bikini Bottom (USA)
        "a8bf9e8e47d755c00323645d87871466081431a645c6f8cb65af6663c8ec9266",
        // Nickelodeon The SpongeBob SquarePants Movie (USA) (Rev 1)
        "524e8863d2688cb5d44efa9334be35f391cbd26986366bcdb25254d18dc968cf",
        // Sock Expedition Extreme 1.6
        "94e02a3c8abf314a875e63265d9c2438b461565d78d3083d70965aef001e3406",
        // Movie Mashup 1.0
        "a1f0fcca4d96a010a6e9bf2016d60209933aae2b0dded267f1ae7b1c6a88c6fd",
        // Second Strike 1.02.6
        "4a4958e70a6e5d8228ebf6abc7aa2c6b105fe9f920162d1a2f6869ded4550b4a",
        // Floating Block Forever 2023-02-11
        "f6c77e8f4abdf8c40250c5563042a0ed10a0f6d310efa3e3c2fb1958d86c663f",
        // Valley of the Lost 1.2
        "290ba8aa946eaedaaf8ac60cbb12767a5589340b0a7cf23958c68dd6ef562d0b",
        // SpongeBob and the Pit of 100 Trials 2.0 (Hacked Header)
        "c202295a4fecf5a6e8395872402474a7d27a5e7fe9ec61e1bdc0b2be69fc506f");

    /// <summary>
    /// Checks whether a game has exactly the files of a disc with achievements.
    /// </summary>
    /// <param name="manifest">The game's files.</param>
    public static bool Contains(Manifest manifest) => identities.Contains(manifest.Identity.ToString());
}
