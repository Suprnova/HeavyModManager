using HeavyModManager.App.Transfers;

namespace HeavyModManager.App.Tests.Transfers;

public class TransferSpeedTests
{
    private readonly ManualTime time = new();

    [Fact]
    public void Update_TooEarly_ReturnsNull()
    {
        TransferSpeed speed = new(time);

        Assert.Null(speed.Update(0));
        time.Advance(0.1);
        Assert.Null(speed.Update(1000));
    }

    [Fact]
    public void Update_SpeedChanged_ForgetsTheOldOne()
    {
        TransferSpeed speed = new(time);
        long done = 0;
        speed.Update(done);
        for (int second = 0; second < 5; second++)
        {
            time.Advance(1);
            Assert.Equal(1000, speed.Update(done += 1000));
        }

        for (int second = 0; second < 3; second++)
        {
            time.Advance(1);
            speed.Update(done += 100);
        }

        Assert.Equal(100, speed.Update(done));
    }

    [Fact]
    public void Update_RareReports_StillGivesASpeed()
    {
        TransferSpeed speed = new(time);
        speed.Update(0);
        time.Advance(10);

        Assert.Equal(50, speed.Update(500));
    }

    private sealed class ManualTime : TimeProvider
    {
        private long now;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => now;

        public void Advance(double seconds) => now += (long)(seconds * TimestampFrequency);
    }
}
