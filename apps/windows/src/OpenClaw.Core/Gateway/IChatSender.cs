namespace OpenClaw.Core.Gateway;

/// <summary>
/// Transport-agnostic contract for sending <c>chat.send</c> RPCs. Phase 3
/// depends on this abstraction so the Talk Mode controller keeps working
/// across gateway reconnects (the underlying <see cref="GatewayClient"/>
/// instance changes every time the connection service reconnects).
/// </summary>
public interface IChatSender
{
    Task<ChatSendResult> SendAsync(ChatSendRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Transport-agnostic contract for the <c>talk.*</c> RPCs (speak, config, mode).
/// </summary>
public interface ITalkSpeaker
{
    Task<TalkSpeakResult> SpeakAsync(TalkSpeakRequest request, CancellationToken cancellationToken = default);
    Task<TalkConfigResult> GetConfigAsync(CancellationToken cancellationToken = default);
    Task<TalkModeResult> SetModeAsync(TalkModeRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Streams <c>chat</c> events keyed by <c>runId</c>. Implementations buffer
/// events per-run and survive gateway reconnects — if the client reconnects
/// mid-run, the stream continues from the new client's events.
/// </summary>
public interface IChatEventStream
{
    /// <summary>
    /// Subscribe to events for a specific run. Yields deltas and the final
    /// event, then completes. Errors in the stream arrive as events with
    /// <see cref="ChatEventState.Error"/>, not thrown exceptions.
    /// </summary>
    IAsyncEnumerable<ChatEvent> WaitForRunAsync(string runId, CancellationToken cancellationToken);
}
