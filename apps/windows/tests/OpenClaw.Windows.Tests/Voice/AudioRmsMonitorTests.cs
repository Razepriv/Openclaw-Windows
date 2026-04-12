using FluentAssertions;
using OpenClaw.Node.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class AudioRmsMonitorTests
{
    [Fact]
    public void SilentFrame_ProducesNearZeroLevel()
    {
        var monitor = new AudioRmsMonitor(smoothing: 0.0);
        monitor.Feed(new short[512]);
        monitor.Level.Should().BeApproximately(0.0, 1e-9);
    }

    [Fact]
    public void FullAmplitudeFrame_ProducesLevelNearOne()
    {
        var monitor = new AudioRmsMonitor(smoothing: 0.0);
        var frame = new short[512];
        Array.Fill(frame, short.MaxValue);
        monitor.Feed(frame);
        monitor.Level.Should().BeGreaterThan(0.9);
        monitor.Level.Should().BeLessThanOrEqualTo(1.0);
    }

    [Fact]
    public void ThousandHertzTone_HasExpectedRms()
    {
        // A 1 kHz sine at half amplitude: RMS = (0.5) / sqrt(2) ≈ 0.3535.
        var monitor = new AudioRmsMonitor(smoothing: 0.0);
        var frame = new short[16000 / 10]; // 100 ms worth
        const double half = 0.5;
        for (int i = 0; i < frame.Length; i++)
        {
            double t = i / 16000.0;
            frame[i] = (short)(Math.Sin(2.0 * Math.PI * 1000.0 * t) * half * short.MaxValue);
        }
        monitor.Feed(frame);
        monitor.Level.Should().BeApproximately(0.5 / Math.Sqrt(2.0), 0.02);
    }

    [Fact]
    public void Reset_ClearsLevel()
    {
        var monitor = new AudioRmsMonitor(smoothing: 0.0);
        var frame = new short[512];
        Array.Fill(frame, short.MaxValue);
        monitor.Feed(frame);
        monitor.Level.Should().BeGreaterThan(0.5);
        monitor.Reset();
        monitor.Level.Should().Be(0.0);
    }

    [Fact]
    public void SmoothingFactor_OutOfRange_Throws()
    {
        Action act = () => _ = new AudioRmsMonitor(smoothing: 1.5);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void EmptyFeed_DoesNotChangeLevel()
    {
        var monitor = new AudioRmsMonitor(smoothing: 0.0);
        monitor.Feed(Array.Empty<short>());
        monitor.Level.Should().Be(0.0);
    }
}
