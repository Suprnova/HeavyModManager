using HeavyModManager.Core.Diagnostics;

namespace HeavyModManager.App.Diagnostics;

/// <summary>
/// Decides whether the app can carry on after an exception that nothing caught.
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class UnexpectedErrors(TimeProvider time)
{
    private const int Limit = 5;

    private static readonly TimeSpan window = TimeSpan.FromSeconds(10);

    private readonly Queue<long> recent = [];

    /// <summary>
    /// Records an exception.
    /// </summary>
    /// <returns><see langword="true"/> if the app can carry on; <see langword="false"/> if it's broken, because it's out of memory or the exceptions keep coming.</returns>
    public bool CanContinue(Exception exception)
    {
        Log.Error("Nothing caught this exception.", exception);
        while (recent.TryPeek(out long oldest) && time.GetElapsedTime(oldest) > window)
            recent.Dequeue();

        recent.Enqueue(time.GetTimestamp());
        return exception is not OutOfMemoryException && recent.Count < Limit;
    }
}
