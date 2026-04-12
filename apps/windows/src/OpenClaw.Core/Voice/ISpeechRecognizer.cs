namespace OpenClaw.Core.Voice;

/// <summary>
/// A speech-to-text engine used for the post-trigger utterance capture.
/// Implementations may be backed by <c>Windows.Media.SpeechRecognition</c>,
/// a cloud STT service, or a local model — the coordinator does not care.
/// </summary>
public interface ISpeechRecognizer : IAsyncDisposable
{
    /// <summary>
    /// Begin a recognition session. Returns an async sequence that yields
    /// partial <see cref="SpeechRecognitionEvent"/> entries as the user speaks
    /// and a single final entry when the session completes.
    ///
    /// Cancelling <paramref name="cancellationToken"/> stops the session.
    /// Implementations must drain any native resources on cancellation.
    /// </summary>
    IAsyncEnumerable<SpeechRecognitionEvent> RecognizeAsync(
        string locale,
        CancellationToken cancellationToken);
}

/// <summary>
/// A single partial or final recognition update.
/// </summary>
public sealed class SpeechRecognitionEvent
{
    public required string Text { get; init; }
    public required bool IsFinal { get; init; }
    public double? Confidence { get; init; }
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
}
