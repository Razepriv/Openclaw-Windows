namespace OpenClaw.Core.Voice;

/// <summary>
/// Identifies which input pathway started an active voice session. Mirrors the
/// <c>VoiceSessionCoordinator.Source</c> enum in the macOS companion's
/// <c>VoiceSessionCoordinator.swift</c>.
/// </summary>
public enum VoiceSource
{
    /// <summary>Triggered by the wake-word engine detecting a keyword.</summary>
    WakeWord,

    /// <summary>Triggered by the user holding the push-to-talk hotkey.</summary>
    PushToTalk,
}
