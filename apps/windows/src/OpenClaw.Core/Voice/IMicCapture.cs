namespace OpenClaw.Core.Voice;

/// <summary>
/// Microphone capture pipeline. Yields fixed-size 16 kHz mono 16-bit PCM
/// frames for as long as the caller keeps iterating. Stopping iteration
/// (via cancellation) releases the mic.
/// </summary>
public interface IMicCapture : IAsyncDisposable
{
    /// <summary>
    /// Human-readable name of the current device (falls back to the default
    /// capture endpoint when not configured).
    /// </summary>
    string DeviceName { get; }

    /// <summary>Exact sample count per yielded frame.</summary>
    int FrameLength { get; }

    /// <summary>Sample rate of the yielded frames, always <c>16000</c> Hz.</summary>
    int SampleRate { get; }

    /// <summary>
    /// Start capture and begin yielding frames. Implementations must open the
    /// mic lazily so that simply constructing the object does not touch audio
    /// hardware — callers that never iterate should release zero resources.
    /// </summary>
    IAsyncEnumerable<short[]> ReadFramesAsync(CancellationToken cancellationToken);
}
