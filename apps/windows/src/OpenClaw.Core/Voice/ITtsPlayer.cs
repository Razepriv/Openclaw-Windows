namespace OpenClaw.Core.Voice;

/// <summary>
/// Plays an in-memory audio buffer returned by <c>talk.speak</c>. The Windows
/// implementation uses NAudio (MP3 or WAV); Core depends only on this
/// interface so the controller stays testable with a fake player.
/// </summary>
public interface ITtsPlayer : IAsyncDisposable
{
    /// <summary>
    /// Play an audio buffer through the default output device. Returns when
    /// playback completes naturally, is cancelled by the token, or
    /// <see cref="Stop"/> is called.
    /// </summary>
    /// <param name="audioBytes">Raw audio bytes (typically MP3 or WAV).</param>
    /// <param name="mimeType">
    /// Optional MIME type from the gateway (for example <c>audio/mpeg</c>).
    /// Used to select the correct NAudio reader.
    /// </param>
    /// <param name="cancellationToken">Cancels playback.</param>
    Task PlayAsync(
        byte[] audioBytes,
        string? mimeType,
        CancellationToken cancellationToken);

    /// <summary>Stop any in-flight playback immediately.</summary>
    void Stop();

    /// <summary>True while a playback is currently active.</summary>
    bool IsPlaying { get; }
}
