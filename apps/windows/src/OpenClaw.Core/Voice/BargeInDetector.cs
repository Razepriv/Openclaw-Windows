namespace OpenClaw.Core.Voice;

/// <summary>
/// Watches microphone RMS while the assistant is speaking and fires
/// <see cref="BargeInFired"/> when the user begins speaking over the reply.
///
/// The detector uses two inputs:
/// <list type="bullet">
///   <item>RMS threshold — only frames above this level count toward the spike window</item>
///   <item>Sustain duration — the spike must hold above threshold for this long</item>
/// </list>
///
/// This prevents single-frame spikes (keyboard clicks, room echo, speaker
/// bleed-through) from cancelling playback. The coordinator calls
/// <see cref="Start"/> when TTS playback begins, feeds RMS per frame with
/// <see cref="Feed"/>, and calls <see cref="Reset"/> when playback ends.
/// </summary>
public sealed class BargeInDetector
{
    private readonly double _threshold;
    private readonly TimeSpan _sustain;
    private DateTimeOffset? _spikeStartedAt;
    private bool _fired;

    /// <summary>
    /// Raised once per activation when the user sustained RMS above threshold
    /// for the full sustain window. Subscribers are expected to cancel playback
    /// and restart capture.
    /// </summary>
    public event EventHandler? BargeInFired;

    public BargeInDetector(double threshold, TimeSpan sustain)
    {
        if (threshold < 0 || threshold > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(threshold), "must be in [0, 1]");
        }
        if (sustain <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(sustain), "must be positive");
        }
        _threshold = threshold;
        _sustain = sustain;
    }

    /// <summary>
    /// Start watching. Clears any previous spike state.
    /// </summary>
    public void Start()
    {
        _spikeStartedAt = null;
        _fired = false;
    }

    /// <summary>
    /// Feed the latest mic RMS level. The detector internally accumulates
    /// sustained above-threshold time and fires exactly once per activation.
    /// </summary>
    public void Feed(double rms, DateTimeOffset now)
    {
        if (_fired) return;

        if (rms >= _threshold)
        {
            _spikeStartedAt ??= now;
            if (now - _spikeStartedAt.Value >= _sustain)
            {
                _fired = true;
                try { BargeInFired?.Invoke(this, EventArgs.Empty); }
                catch { /* subscribers must not break the detector */ }
            }
        }
        else
        {
            _spikeStartedAt = null;
        }
    }

    /// <summary>Reset the detector to idle — call on playback-end or cancel.</summary>
    public void Reset()
    {
        _spikeStartedAt = null;
        _fired = false;
    }

    /// <summary>True after the detector has fired until <see cref="Reset"/>.</summary>
    public bool HasFired => _fired;
}
