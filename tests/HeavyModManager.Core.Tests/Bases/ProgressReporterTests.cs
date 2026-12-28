using HeavyModManager.Core.Bases;

namespace HeavyModManager.Core.Tests.Bases;

public sealed class ProgressReporterTests
{
    [Fact]
    public void Add_FromSeveralThreads_ReportsEveryPercentInOrder()
    {
        const int Total = 100_000;
        List<FileProgress> reports = [];
        ProgressReporter reporter = new(new InlineProgress(reports.Add), Total);

        Parallel.For(0, Total, _ => reporter.Add(1));

        Assert.Equal(Enumerable.Range(0, 101).Select(percent => new FileProgress(percent * Total / 100, Total)), reports);
    }

    private sealed class InlineProgress(Action<FileProgress> report) : IProgress<FileProgress>
    {
        public void Report(FileProgress value) => report(value);
    }
}
