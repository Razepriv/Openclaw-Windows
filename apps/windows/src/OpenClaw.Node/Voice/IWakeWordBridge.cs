namespace OpenClaw.Node.Voice;

/// <summary>
/// Abstraction over the process-level wake-word detector transport. A concrete
/// implementation (<see cref="PythonWakeWordBridge"/>) launches a Python
/// subprocess and speaks the OpenClaw wake-word stdio protocol. Tests
/// substitute a fake bridge so the engine can be exercised without spinning up
/// a real Python interpreter or OpenWakeWord model.
///
/// Wire protocol (stdio):
/// <list type="bullet">
///   <item>
///     <c>stdin</c> receives raw 16 kHz / 16-bit / mono PCM in fixed
///     1280-sample (2560-byte) frames. No framing headers — the Python side
///     calls <c>sys.stdin.buffer.read(2560)</c> in a tight loop.
///   </item>
///   <item>
///     <c>stdout</c> emits one JSON line per detection:
///     <c>{"event":"ready"}</c> on startup,
///     <c>{"event":"wake","keyword":"jarvis","confidence":0.82}</c> per hit,
///     <c>{"event":"error","message":"..."}</c> on fatal errors.
///   </item>
///   <item>
///     The bridge is cooperative: closing <c>stdin</c> makes the Python side
///     exit cleanly; <see cref="DisposeAsync"/> does exactly that.
///   </item>
/// </list>
/// </summary>
public interface IWakeWordBridge : IAsyncDisposable
{
    /// <summary>
    /// Fired when the Python side has loaded its models and is ready to
    /// receive audio. Callers should not write frames until this fires.
    /// </summary>
    event EventHandler? Ready;

    /// <summary>
    /// Fired when a wake-word detection arrives from the Python side.
    /// </summary>
    event EventHandler<WakeWordDetection>? Detected;

    /// <summary>
    /// Fired when the Python side reports a fatal error and the bridge
    /// will stop accepting further frames. The engine surfaces this as a
    /// log warning and stops.
    /// </summary>
    event EventHandler<string>? Failed;

    /// <summary>Whether <see cref="Ready"/> has been received.</summary>
    bool IsReady { get; }

    /// <summary>
    /// Send a PCM frame to the bridge. The frame must be exactly
    /// <see cref="OpenWakeWordEngine.FrameSamples"/> samples (1280) — callers
    /// are responsible for re-framing mic input to this size.
    /// </summary>
    void SendFrame(short[] pcm16);

    /// <summary>
    /// Start the underlying transport. Synchronous so the engine can surface
    /// startup errors immediately during <see cref="OpenWakeWordEngine"/>
    /// construction.
    /// </summary>
    void Start();
}

/// <summary>
/// A single wake-word detection event.
/// </summary>
public sealed class WakeWordDetection
{
    public required string Keyword { get; init; }
    public double Confidence { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
}
