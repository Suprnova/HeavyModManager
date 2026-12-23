using HeavyModManager.Core.Games;

namespace HeavyModManager.Core.Discs;

/// <summary>
/// The files of a game disc, whatever it's stored as.
/// </summary>
/// <remarks>
/// Every way of storing the same disc lists the same files with the same contents.
/// </remarks>
public interface IDisc : IDisposable
{
    /// <summary>
    /// Gets what the disc's header says it is.
    /// </summary>
    DiscId Id { get; }

    /// <summary>
    /// Gets every file on the disc, including its system files.
    /// </summary>
    IReadOnlyList<DiscFile> Files { get; }
}
