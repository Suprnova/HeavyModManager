using HeavyModManager.App.Diagnostics;

namespace HeavyModManager.App.Tests.Diagnostics;

public class UnexpectedErrorsTests
{
    private readonly Clock clock = new();
    private readonly UnexpectedErrors errors;

    public UnexpectedErrorsTests() => errors = new(clock);

    [Fact]
    public void CanContinue_ExceptionsFarApart_IsTrue()
    {
        for (int i = 0; i < 20; i++)
        {
            clock.Now += TimeSpan.FromSeconds(3);

            Assert.True(errors.CanContinue(new InvalidOperationException()));
        }
    }

    [Fact]
    public void CanContinue_ExceptionsKeepComing_IsFalse()
    {
        bool[] results = [.. Enumerable.Range(0, 5).Select(_ => errors.CanContinue(new InvalidOperationException()))];

        Assert.Equal([true, true, true, true, false], results);
    }

    [Fact]
    public void CanContinue_OutOfMemory_IsFalse() => Assert.False(errors.CanContinue(new InsufficientMemoryException()));

    private sealed class Clock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
    }
}
