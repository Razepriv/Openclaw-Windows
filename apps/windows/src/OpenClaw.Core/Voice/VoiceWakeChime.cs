namespace OpenClaw.Core.Voice;

/// <summary>
/// Chime sound identifier. Mirrors the macOS <c>VoiceWakeChime</c> enum.
/// Concrete playback of each kind lives in the Windows node layer.
/// </summary>
public enum VoiceWakeChime
{
    /// <summary>No chime.</summary>
    None,

    /// <summary>Short, quiet acknowledgment (default for trigger).</summary>
    Subtle,

    /// <summary>Distinctive two-tone chime.</summary>
    Classic,

    /// <summary>User-provided WAV file (path configured out-of-band).</summary>
    Custom,
}
