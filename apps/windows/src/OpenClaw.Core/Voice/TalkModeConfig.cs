using System.Text.Json.Serialization;

namespace OpenClaw.Core.Voice;

/// <summary>
/// Persisted Talk Mode settings. Stored under
/// <c>NodeConfig.TalkMode</c> in <c>~/.openclaw/openclaw.json</c>.
///
/// Disabled by default — users opt in from Settings once a TTS provider is
/// configured on the gateway. Phase 2 Voice Wake still works in single-turn
/// mode when this is off.
/// </summary>
public sealed class TalkModeConfig
{
    /// <summary>Master switch. Opt-in.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    /// <summary>
    /// Optional voice id override forwarded to <c>talk.speak</c>. Leave null
    /// to let the gateway pick the provider's default voice.
    /// </summary>
    [JsonPropertyName("voiceId")]
    public string? VoiceId { get; set; }

    /// <summary>
    /// Optional model id override (ElevenLabs: <c>eleven_v3</c>, <c>eleven_turbo_v2_5</c>, etc.).
    /// </summary>
    [JsonPropertyName("modelId")]
    public string? ModelId { get; set; }

    /// <summary>
    /// Optional BCP-47 language override for the TTS request, independent of
    /// the Phase 2 <see cref="VoiceWakeConfig.Locale"/>.
    /// </summary>
    [JsonPropertyName("language")]
    public string? Language { get; set; }

    /// <summary>
    /// Speech rate (0.5..2.0). 1.0 = natural.
    /// </summary>
    [JsonPropertyName("speed")]
    public double? Speed { get; set; }

    /// <summary>
    /// When true, keep listening for a follow-up turn after each reply. When
    /// false, the conversation dismisses after the first reply (single-turn).
    /// </summary>
    [JsonPropertyName("continueAfterReply")]
    public bool ContinueAfterReply { get; set; } = true;

    /// <summary>
    /// Hard cap on turns in one conversation. Prevents runaway sessions when
    /// <see cref="ContinueAfterReply"/> is true.
    /// </summary>
    [JsonPropertyName("maxTurnsPerSession")]
    public int MaxTurnsPerSession { get; set; } = 10;

    /// <summary>
    /// RMS threshold (0..1) that triggers a barge-in during TTS playback.
    /// A spike above this level for <see cref="BargeInSustainMs"/> cancels
    /// playback and starts a new capture.
    /// </summary>
    [JsonPropertyName("bargeInRmsThreshold")]
    public double BargeInRmsThreshold { get; set; } = 0.08;

    /// <summary>
    /// How long the mic RMS must stay above <see cref="BargeInRmsThreshold"/>
    /// before barge-in fires. Prevents single-frame spikes from cancelling
    /// playback.
    /// </summary>
    [JsonPropertyName("bargeInSustainMs")]
    public int BargeInSustainMs { get; set; } = 400;

    /// <summary>
    /// Silence (in seconds) between turns before the conversation auto-ends
    /// with no further capture.
    /// </summary>
    [JsonPropertyName("interTurnSilenceSeconds")]
    public double InterTurnSilenceSeconds { get; set; } = 6.0;

    /// <summary>
    /// How long to wait for the assistant's <c>chat</c> final event before
    /// giving up. Matches the macOS default.
    /// </summary>
    [JsonPropertyName("replyTimeoutSeconds")]
    public int ReplyTimeoutSeconds { get; set; } = 45;

    public void Normalize()
    {
        if (BargeInRmsThreshold < 0.0) BargeInRmsThreshold = 0.0;
        if (BargeInRmsThreshold > 1.0) BargeInRmsThreshold = 1.0;
        if (BargeInSustainMs < 50) BargeInSustainMs = 50;
        if (BargeInSustainMs > 5_000) BargeInSustainMs = 5_000;
        if (MaxTurnsPerSession < 1) MaxTurnsPerSession = 1;
        if (MaxTurnsPerSession > 100) MaxTurnsPerSession = 100;
        if (InterTurnSilenceSeconds <= 0) InterTurnSilenceSeconds = 6.0;
        if (ReplyTimeoutSeconds < 5) ReplyTimeoutSeconds = 5;
        if (ReplyTimeoutSeconds > 300) ReplyTimeoutSeconds = 300;
        if (Speed is { } s)
        {
            if (s < 0.5) Speed = 0.5;
            if (s > 2.0) Speed = 2.0;
        }
    }

    public TalkModeConfig Clone() => new()
    {
        Enabled = Enabled,
        VoiceId = VoiceId,
        ModelId = ModelId,
        Language = Language,
        Speed = Speed,
        ContinueAfterReply = ContinueAfterReply,
        MaxTurnsPerSession = MaxTurnsPerSession,
        BargeInRmsThreshold = BargeInRmsThreshold,
        BargeInSustainMs = BargeInSustainMs,
        InterTurnSilenceSeconds = InterTurnSilenceSeconds,
        ReplyTimeoutSeconds = ReplyTimeoutSeconds,
    };
}
