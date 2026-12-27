namespace HeavyModManager.Core.Bases;

/// <summary>
/// Reports progress when it reaches another percent.
/// </summary>
internal sealed class ProgressReporter
{
    private readonly IProgress<FileProgress>? progress;
    private readonly long total;
    private long completed;

    public ProgressReporter(IProgress<FileProgress>? progress, long total)
    {
        this.progress = progress;
        this.total = total;
        progress?.Report(new(0, total));
    }

    public void Add(long size)
    {
        long previous = completed;
        completed += size;
        if (completed * 100 / Math.Max(total, 1) > previous * 100 / Math.Max(total, 1))
            progress?.Report(new(completed, total));
    }
}
