namespace OpenClaw.Node.Voice;

/// <summary>
/// Cheap rolling-window RMS level monitor. Consumers feed raw 16-bit PCM
/// frames and read a normalized 0..1 level out. The result is used by the
/// Voice Wake overlay orb to show mic activity.
/// </summary>
public sealed class AudioRmsMonitor
{
    private const double Int16Max = 32768.0;

    private double _ewmaRms;
    private readonly double _alpha;

    /// <param name="smoothing">0..1. Higher = smoother, slower. Default 0.85.</param>
    public AudioRmsMonitor(double smoothing = 0.85)
    {
        if (smoothing < 0.0 || smoothing >= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(smoothing), "must be in [0, 1)");
        }
        _alpha = 1.0 - smoothing;
    }

    /// <summary>Most recent smoothed RMS level, in [0, 1].</summary>
    public double Level => _ewmaRms;

    /// <summary>Feed one PCM frame and update the smoothed level.</summary>
    public void Feed(ReadOnlySpan<short> pcm16)
    {
        if (pcm16.IsEmpty)
        {
            return;
        }
        double sumSquares = 0.0;
        for (int i = 0; i < pcm16.Length; i++)
        {
            double normalized = pcm16[i] / Int16Max;
            sumSquares += normalized * normalized;
        }
        double rms = Math.Sqrt(sumSquares / pcm16.Length);
        _ewmaRms = (_alpha * rms) + ((1.0 - _alpha) * _ewmaRms);
        if (_ewmaRms > 1.0) _ewmaRms = 1.0;
        if (_ewmaRms < 0.0) _ewmaRms = 0.0;
    }

    /// <summary>Reset the smoothed level to zero (e.g. on session start).</summary>
    public void Reset() => _ewmaRms = 0.0;
}
