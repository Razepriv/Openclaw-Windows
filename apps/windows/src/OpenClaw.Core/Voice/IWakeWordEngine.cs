namespace OpenClaw.Core.Voice;

/// <summary>
/// Offline wake-word detector. Implementations receive fixed-size 16-bit PCM
/// frames at 16 kHz mono and return the matched keyword index or -1.
/// Implementations are not required to be thread-safe; the coordinator drives
/// them from a single capture thread.
/// </summary>
public interface IWakeWordEngine : IDisposable
{
    /// <summary>
    /// The list of registered wake words, in the same order as the indices
    /// returned by <see cref="ProcessFrame(short[])"/>.
    /// </summary>
    IReadOnlyList<string> Keywords { get; }

    /// <summary>
    /// Number of samples each frame must contain. Implementations may throw
    /// <see cref="ArgumentException"/> when a caller passes a wrongly-sized buffer.
    /// </summary>
    int FrameLength { get; }

    /// <summary>
    /// Process a single 16 kHz / 16-bit / mono PCM frame. Returns the index of
    /// the matched keyword within <see cref="Keywords"/>, or -1 when no match.
    /// </summary>
    int ProcessFrame(short[] pcm16);
}
