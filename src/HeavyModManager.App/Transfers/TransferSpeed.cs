namespace HeavyModManager.App.Transfers;

/// <summary>
/// Works out how fast an operation has been going for the last few seconds.
/// </summary>
internal sealed class TransferSpeed(TimeProvider time)
{
    private static readonly TimeSpan window = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan minimum = TimeSpan.FromMilliseconds(500);

    private readonly Queue<(long Timestamp, long Bytes)> samples = [];

    /// <param name="completedBytes">How much is done so far.</param>
    /// <returns>The speed in bytes per second, or <see langword="null"/> while it's too early to tell.</returns>
    public long? Update(long completedBytes)
    {
        long now = time.GetTimestamp();
        samples.Enqueue((now, completedBytes));

        // Two samples always remain, however far apart, because a slow drive reports rarely.
        while (samples.Count > 2 && time.GetElapsedTime(samples.Peek().Timestamp, now) > window)
            samples.Dequeue();

        (long start, long startBytes) = samples.Peek();
        TimeSpan elapsed = time.GetElapsedTime(start, now);
        return elapsed < minimum ? null : (long)((completedBytes - startBytes) / elapsed.TotalSeconds);
    }
}
