namespace HeavyModManager.Core.Builds;

/// <summary>
/// How a game's files are laid out for an emulator to start.
/// </summary>
public enum BuildKind
{
    /// <summary>An extracted folder of hard links, started from <c>sys/main.dol</c>.</summary>
    Folder,

    /// <summary>An uncompressed disc image with the disc's original layout.</summary>
    OriginalImage,
}
