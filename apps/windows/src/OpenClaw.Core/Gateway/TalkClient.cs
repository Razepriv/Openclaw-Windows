using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Thin wrapper around <see cref="GatewayClient"/> for the <c>talk.*</c> RPCs:
/// <c>talk.speak</c> (server-side TTS), <c>talk.config</c> (query the active
/// provider), and <c>talk.mode</c> (broadcast talk-active state).
///
/// Schemas: <c>src/gateway/protocol/schema/channels.ts</c>.
/// Handlers: <c>src/gateway/server-methods/talk.ts</c>.
///
/// Phase 3's Talk Mode controller calls <see cref="SpeakAsync"/> with the
/// assistant's final reply text and decodes the returned audio. No client-side
/// TTS API key is needed — whichever provider the gateway has configured
/// handles synthesis server-side.
/// </summary>
public sealed class TalkClient : ITalkSpeaker
{
    public const string SpeakMethod = "talk.speak";
    public const string ConfigMethod = "talk.config";
    public const string ModeMethod = "talk.mode";

    private readonly GatewayClient _client;

    public TalkClient(GatewayClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<TalkSpeakResult> SpeakAsync(
        TalkSpeakRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var text = (request.Text ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return TalkSpeakResult.Failure("EMPTY", "text is empty");
        }

        var dto = new TalkSpeakDto
        {
            Text = text,
            VoiceId = request.VoiceId,
            ModelId = request.ModelId,
            OutputFormat = request.OutputFormat,
            Speed = request.Speed,
            RateWpm = request.RateWpm,
            Stability = request.Stability,
            Similarity = request.Similarity,
            Style = request.Style,
            SpeakerBoost = request.SpeakerBoost,
            Seed = request.Seed,
            Normalize = request.Normalize,
            Language = request.Language,
            LatencyTier = request.LatencyTier,
        };
        var node = JsonSerializer.SerializeToNode(dto, ProtocolJson.Options);

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                SpeakMethod,
                node,
                timeout: TimeSpan.FromSeconds(30),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return TalkSpeakResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            var code = response.Error?.Code ?? "UNKNOWN";
            var msg = response.Error?.Message ?? "talk.speak failed with no payload";
            return TalkSpeakResult.Failure(code, msg);
        }

        var base64 = payload["audioBase64"]?.GetValue<string>();
        if (string.IsNullOrEmpty(base64))
        {
            return TalkSpeakResult.Failure("EMPTY_AUDIO", "talk.speak returned empty audioBase64");
        }

        byte[] audioBytes;
        try
        {
            audioBytes = Convert.FromBase64String(base64);
        }
        catch (FormatException ex)
        {
            return TalkSpeakResult.Failure("BAD_BASE64", $"audioBase64 not valid base64: {ex.Message}");
        }

        return TalkSpeakResult.Success(
            audioBytes,
            provider: payload["provider"]?.GetValue<string>(),
            outputFormat: payload["outputFormat"]?.GetValue<string>(),
            mimeType: payload["mimeType"]?.GetValue<string>(),
            fileExtension: payload["fileExtension"]?.GetValue<string>(),
            voiceCompatible: payload["voiceCompatible"]?.GetValue<bool>());
    }

    public async Task<TalkConfigResult> GetConfigAsync(CancellationToken cancellationToken = default)
    {
        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                ConfigMethod,
                parameters: JsonNode.Parse("{}"),
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return TalkConfigResult.Failure("TRANSPORT", ex.Message);
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return TalkConfigResult.Failure(
                response.Error?.Code ?? "UNKNOWN",
                response.Error?.Message ?? "talk.config failed");
        }

        var config = payload["config"] as JsonObject;
        var talk = config?["talk"] as JsonObject;
        var resolved = talk?["resolved"] as JsonObject;

        return new TalkConfigResult
        {
            Ok = true,
            ResolvedProvider = resolved?["provider"]?.GetValue<string>(),
            InterruptOnSpeech = talk?["interruptOnSpeech"]?.GetValue<bool>(),
            SilenceTimeoutMs = talk?["silenceTimeoutMs"]?.GetValue<int>(),
            SessionMainKey = (config?["session"] as JsonObject)?["mainKey"]?.GetValue<string>(),
            RawPayload = payload,
        };
    }

    public async Task<TalkModeResult> SetModeAsync(
        TalkModeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var dto = new TalkModeDto { Enabled = request.Enabled, Phase = request.Phase };
        var node = JsonSerializer.SerializeToNode(dto, ProtocolJson.Options);

        ResponseFrame response;
        try
        {
            response = await _client.RequestAsync(
                ModeMethod,
                node,
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new TalkModeResult { Ok = false, ErrorCode = "TRANSPORT", ErrorMessage = ex.Message };
        }

        if (!response.Ok || response.Payload is not JsonObject payload)
        {
            return new TalkModeResult
            {
                Ok = false,
                ErrorCode = response.Error?.Code ?? "UNKNOWN",
                ErrorMessage = response.Error?.Message ?? "talk.mode failed",
            };
        }

        return new TalkModeResult
        {
            Ok = true,
            Enabled = payload["enabled"]?.GetValue<bool>(),
            Phase = payload["phase"]?.GetValue<string>(),
            Timestamp = payload["ts"]?.GetValue<long>(),
        };
    }

    private sealed class TalkSpeakDto
    {
        [JsonPropertyName("text")]
        public required string Text { get; init; }

        [JsonPropertyName("voiceId")]
        public string? VoiceId { get; init; }

        [JsonPropertyName("modelId")]
        public string? ModelId { get; init; }

        [JsonPropertyName("outputFormat")]
        public string? OutputFormat { get; init; }

        [JsonPropertyName("speed")]
        public double? Speed { get; init; }

        [JsonPropertyName("rateWpm")]
        public int? RateWpm { get; init; }

        [JsonPropertyName("stability")]
        public double? Stability { get; init; }

        [JsonPropertyName("similarity")]
        public double? Similarity { get; init; }

        [JsonPropertyName("style")]
        public double? Style { get; init; }

        [JsonPropertyName("speakerBoost")]
        public bool? SpeakerBoost { get; init; }

        [JsonPropertyName("seed")]
        public int? Seed { get; init; }

        [JsonPropertyName("normalize")]
        public string? Normalize { get; init; }

        [JsonPropertyName("language")]
        public string? Language { get; init; }

        [JsonPropertyName("latencyTier")]
        public int? LatencyTier { get; init; }
    }

    private sealed class TalkModeDto
    {
        [JsonPropertyName("enabled")]
        public required bool Enabled { get; init; }

        [JsonPropertyName("phase")]
        public string? Phase { get; init; }
    }
}
