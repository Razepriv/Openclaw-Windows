using FluentAssertions;
using OpenClaw.Core.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class BargeInDetectorTests
{
    [Fact]
    public void Ctor_OutOfRangeThreshold_Throws()
    {
        Action low = () => _ = new BargeInDetector(-0.1, TimeSpan.FromMilliseconds(200));
        low.Should().Throw<ArgumentOutOfRangeException>();

        Action high = () => _ = new BargeInDetector(1.1, TimeSpan.FromMilliseconds(200));
        high.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Ctor_NonPositiveSustain_Throws()
    {
        Action act = () => _ = new BargeInDetector(0.1, TimeSpan.Zero);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SilentFrames_DoNotFire()
    {
        var detector = new BargeInDetector(0.1, TimeSpan.FromMilliseconds(200));
        bool fired = false;
        detector.BargeInFired += (_, _) => fired = true;
        detector.Start();

        var start = DateTimeOffset.UtcNow;
        for (int i = 0; i < 50; i++)
        {
            detector.Feed(0.01, start.AddMilliseconds(i * 10));
        }

        fired.Should().BeFalse();
        detector.HasFired.Should().BeFalse();
    }

    [Fact]
    public void SingleSpike_DoesNotFire_WithoutSustain()
    {
        var detector = new BargeInDetector(0.1, TimeSpan.FromMilliseconds(400));
        bool fired = false;
        detector.BargeInFired += (_, _) => fired = true;
        detector.Start();

        var start = DateTimeOffset.UtcNow;
        detector.Feed(0.5, start);
        // After a single spike, drop back below threshold — no sustain window achieved.
        detector.Feed(0.01, start.AddMilliseconds(50));
        detector.Feed(0.01, start.AddMilliseconds(100));

        fired.Should().BeFalse();
    }

    [Fact]
    public void SustainedSpike_FiresOnce_AfterWindow()
    {
        var detector = new BargeInDetector(0.1, TimeSpan.FromMilliseconds(400));
        int fireCount = 0;
        detector.BargeInFired += (_, _) => fireCount++;
        detector.Start();

        var start = DateTimeOffset.UtcNow;
        detector.Feed(0.5, start);
        detector.Feed(0.5, start.AddMilliseconds(200));
        detector.Feed(0.5, start.AddMilliseconds(450)); // >400ms — sustain hit
        detector.Feed(0.5, start.AddMilliseconds(600)); // extra sustained frame

        fireCount.Should().Be(1, "detector fires exactly once per activation");
        detector.HasFired.Should().BeTrue();
    }

    [Fact]
    public void Reset_AllowsRetrigger()
    {
        var detector = new BargeInDetector(0.1, TimeSpan.FromMilliseconds(200));
        int fires = 0;
        detector.BargeInFired += (_, _) => fires++;
        detector.Start();

        var t0 = DateTimeOffset.UtcNow;
        detector.Feed(0.5, t0);
        detector.Feed(0.5, t0.AddMilliseconds(250));
        fires.Should().Be(1);

        detector.Reset();
        detector.Start();
        var t1 = t0.AddSeconds(10);
        detector.Feed(0.5, t1);
        detector.Feed(0.5, t1.AddMilliseconds(250));
        fires.Should().Be(2, "after reset + start a second sustained spike fires again");
    }
}
