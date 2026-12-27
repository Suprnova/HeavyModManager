using HeavyModManager.Core.Storage;
using System.Collections.Frozen;

namespace HeavyModManager.Core.Bases;

/// <summary>
/// Recognises official discs by all of their files. A disc's header can't tell them from mods, which often keep the original's game ID.
/// </summary>
internal static class KnownReleases
{
    // The identities of the manifests of discs whose images match Redump's checksums, with Redump's names.
    private static readonly FrozenSet<string> identities = FrozenSet.Create(
        StringComparer.Ordinal,
        // Scooby-Doo! La Nuit des 100 Frissons (France)
        "4a57dca92b90ed1cd95b7a44123e68b949f0807e69e7907bc1ccf6e3eb7abafb",
        // Scooby-Doo! Nacht der 100 Schrecken (Germany)
        "4a649155ac8587039ee0cbba19b44ea12927a994a5f0acc7310e93bbd6c7a6ce",
        // Scooby-Doo! Night of 100 Frights (Europe)
        "3d8f6a3757ba1eba573e437e0b2bb19d0d8809de051465d9d54a88afbe8dacee",
        // Scooby-Doo! Night of 100 Frights (USA)
        "b3237bd2f5a371825ccbecbd6f93423535d197366bb81380811882a730eec5ce",
        // Scooby-Doo! Night of 100 Frights (USA) (Rev 1)
        "82dc4f14dc09049e95b975c315180ffd757636338b09c5e2569a05046eab6b1b",
        // 2 Games in 1 - Nickelodeon SpongeBob Schwammkopf - Der Film + Nickelodeon SpongeBob Schwammkopf - Schlacht um Bikini Bottom (Germany) (Disc 2)
        "ff361955cc39e2a6f0537d420c62a4e675da0802f4524b7361e89f389cd0297d",
        // Nickelodeon SpongeBob SquarePants - Battle for Bikini Bottom (Europe)
        "55d47f1fa8f83b64e49e974bce8d5e090a634ad79806744b270596adc65d253f",
        // Nickelodeon SpongeBob SquarePants - Battle for Bikini Bottom (USA)
        "a8bf9e8e47d755c00323645d87871466081431a645c6f8cb65af6663c8ec9266",
        // Nickelodeon SpongeBob SquarePants - Battle for Bikini Bottom (USA) (Beta) (2003-10-01)
        "0de4e28db26c064f17a13fe3344b390412bafcb0639535482e1eb113a414dd8d",
        // 2 Games in 1 - Bob L'eponge - Le Film + Tak 2 - Le Sceptre des Reves (France) (Fr,Nl) (Disc 1) (Bob L'eponge - Le Film)
        "bc24c52b305a4da02527c9e532692b36382938cdd3c418cbe5566733a1e48ead",
        // 2 Games in 1 - Nickelodeon SpongeBob Schwammkopf - Der Film + Nickelodeon SpongeBob Schwammkopf - Schlacht um Bikini Bottom (Germany) (Disc 1)
        "8fa3604cac0cdc55cbad539ec5190e1e3851871a2b30d4b9fda1830d435247c9",
        // Nickelodeon SpongeBob Schwammkopf - Der Film (Germany)
        "c8eed4290571ffd151de38da8f0cb6bef0c14a385790b725e2e48d24d0885853",
        // Nickelodeon The SpongeBob SquarePants Movie (Europe)
        "d28bd32c63bfd5e3613d77f8037b714a7fa831d165bc73fc690433a552143c18",
        // Nickelodeon The SpongeBob SquarePants Movie (Europe) (Fr,Nl)
        "e3dcaefc29cebe68a764fe31638c9aa1158dfece6810d88989dcd85d4330e6bd",
        // Nickelodeon The SpongeBob SquarePants Movie (USA) (Rev 1)
        "524e8863d2688cb5d44efa9334be35f391cbd26986366bcdb25254d18dc968cf",
        // Disney-Pixar Die Unglaublichen (Germany)
        "fef663ab50284c6107e1b3c93976e0126698e636d7f1df8254f9abb530b2cd68",
        // Disney-Pixar Les Indestructibles (France)
        "4fa9fede800e4b2ece6773d64d91a632b6ac5205b17159790321751837b433f1",
        // Disney-Pixar Mr. Incredible (Japan)
        "e8cbdc92290c3fb9daea7ed5e6f89efc75c71be56656761f4a8461d12863489e",
        // Disney-Pixar The Incredibles (Europe)
        "f8b6b10fb3c9938cce96d51b1c4d612ff00aba30f20c616516e4f073c07965fd",
        // Disney-Pixar The Incredibles (Netherlands)
        "9e1781fde83d9a168a6770bf9329f3137a1e380071355d9a2b2be5b8799b1994",
        // Disney-Pixar The Incredibles (USA)
        "00c0f8bc547e283dca2f3bafaeb54bc36046ddd65921275222ecd0d0eced2086",
        // Disney-Pixar Mr. Incredible - Kyouteki Underminer Toujou (Japan)
        "a33777221d9a4c8c865b09be12bcde959ef24254748e0fe67ee1f8afce583641",
        // Disney-Pixar The Incredibles - Rise of the Underminer (Europe) (En,Fr)
        "eeac93a78731a82a251416a46ab26686652d6753acb185a51111d0b37281ae39",
        // Disney-Pixar The Incredibles - Rise of the Underminer (Europe) (Fr,De)
        "438f573cf34485b9f54802368860062f10fb9a52ed4a67573a7fe97ff587fe85",
        // Disney-Pixar The Incredibles - Rise of the Underminer (USA)
        "b498e7194f36ef12199d51f69c4fa76357dd0de303f35e249a982ad9819be82b");

    /// <summary>
    /// Checks whether a game has exactly the files of an official disc.
    /// </summary>
    /// <param name="manifest">The game's files.</param>
    public static bool Contains(Manifest manifest) => identities.Contains(manifest.Identity.ToString());
}
