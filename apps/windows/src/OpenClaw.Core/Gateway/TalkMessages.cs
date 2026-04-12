using System.Text.Json.Nodes;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Strongly-typed request for <c>talk.speak</c>. Mirrors
/// <c>TalkSpeakParamsSchema</c> in
/// <c>src/gateway/protocol/schema/channels.ts:19</c>.
///
/// All optional fields are forwarded to whichever provider the gateway has
/// resolved (ElevenLabs, Deepgram, MLX, etc.) — the Windows client never
/// needs to know which provider is active.
/// </summary>
public sealed class TalkSpeakRequest
{
    public required string Text { get; init; }
    public string? VoiceId { get; init; }
    public string? ModelId { get; init; }
    public string? OutputFormat { get; init; }
    public double? Speed { get; init; }
    public int? RateWpm { get; init; }
    public double? Stability { get; init; }
    public double? Similarity { get; init; }
    public double? Style { get; init; }
    public bool? SpeakerBoost { get; init; }
    public int? Seed { get; init; }
    public string? Normalize { get; init; }
    public string? Language { get; init; }
    public int? LatencyTier { get; init; }
}

/// <summary>
/// Result of <c>talk.speak</c>. Audio is returned as a decoded byte buffer
/// (base64 from the wire has already been unpacked by <c>TalkClient</c>), so
/// downstream consumers just feed it to their player without touching base64.
/// </summary>
public sealed class TalkSpeakResult
{
    public required bool Ok { get; init; }
    public byte[]? AudioBytes { get; init; }
    public string? Provider { get; init; }
    public string? OutputFormat { get; init; }
    public string? MimeType { get; init; }
    public string? FileExtension { get; init; }
    public bool? VoiceCompatible { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static TalkSpeakResult Success(
        byte[] audioBytes,
        string? provider,
        string? outputFormat,
        string? mimeType,
        string? fileExtension,
        bool? voiceCompatible)
        => new()
        {
            Ok = true,
            AudioBytes = audioBytes,
            Provider = provider,
            OutputFormat = outputFormat,
            MimeType = mimeType,
            FileExtension = fileExtension,
            VoiceCompatible = voiceCompatible,
        };

    public static TalkSpeakResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>
/// Result of <c>talk.config</c>. We only expose the fields Phase 3 actually
/// uses — the gateway returns a larger structure that remains opaque in
/// <see cref="RawPayload"/> for future phases.
/// </summary>
public sealed class TalkConfigResult
{
    public required bool Ok { get; init; }
    public string? ResolvedProvider { get; init; }
    public bool? InterruptOnSpeech { get; init; }
    public int? SilenceTimeoutMs { get; init; }
    public string? SessionMainKey { get; init; }
    public JsonNode? RawPayload { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static TalkConfigResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}

/// <summary>Request params for <c>talk.mode</c>.</summary>
public sealed class TalkModeRequest
{
    public required bool Enabled { get; init; }
    public string? Phase { get; init; }
}

/// <summary>Result of <c>talk.mode</c> — matches the server broadcast payload.</summary>
public sealed class TalkModeResult
{
    public required bool Ok { get; init; }
    public bool? Enabled { get; init; }
    public string? Phase { get; init; }
    public long? Timestamp { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
}
