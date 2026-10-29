using System.Text.Json;
using System.Text.Json.Serialization;
using OpenClaw.Core.Canvas;
using OpenClaw.Core.Memory;
using OpenClaw.Core.Update;
using OpenClaw.Core.Voice;

namespace OpenClaw.Core.Config;

/// <summary>
/// Strongly-typed subset of <c>~/.openclaw/openclaw.json</c> that the Windows
/// companion app cares about. Additional keys in the user's config are
/// preserved round-trip through <see cref="AdditionalProperties"/>.
/// </summary>
public sealed class OpenClawConfig
{
    [JsonPropertyName("gateway")]
    public GatewayConfig Gateway { get; set; } = new();

    /// <summary>
    /// Windows companion node settings. Stored in the sidecar
    /// <c>openclaw-windows.json</c> rather than <c>openclaw.json</c> so the
    /// gateway never sees this key (its Zod schema rejects unknown root keys).
    /// <see cref="ConfigStore"/> populates this transparently on Load/Save.
    /// </summary>
    [JsonIgnore]
    public NodeConfig Node { get; set; } = new();

    /// <summary>
    /// Extra top-level keys from the source file. Preserved on save so the
    /// Windows companion never clobbers config sections it doesn't understand
    /// (for example agent/channels/plugins/etc). Stored as
    /// <see cref="JsonElement"/> values — one of the three shapes
    /// System.Text.Json accepts for <see cref="JsonExtensionDataAttribute"/>.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement> AdditionalProperties { get; set; } = new();

    public OpenClawConfig Clone()
    {
        return new OpenClawConfig
        {
            Gateway = Gateway.Clone(),
            Node = Node.Clone(),
            AdditionalProperties = new Dictionary<string, JsonElement>(AdditionalProperties),
        };
    }
}

public sealed class GatewayConfig
{
    /// <summary>
    /// Host to dial. Default <c>127.0.0.1</c>.
    /// Not written to openclaw.json — the gateway schema no longer accepts this
    /// field; local connections always use 127.0.0.1 and remote connections
    /// use GatewayProfileStore.
    /// </summary>
    [JsonIgnore]
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>WebSocket port. Default <c>18789</c>.</summary>
    [JsonPropertyName("port")]
    public int Port { get; set; } = 18789;

    /// <summary>
    /// If true, dial <c>wss://</c>; if false, plain <c>ws://</c>.
    /// Not written to openclaw.json — the gateway schema expects tls to be an
    /// object, not a boolean. Local connections are never TLS.
    /// </summary>
    [JsonIgnore]
    public bool Tls { get; set; }

    /// <summary>
    /// Pinned SPKI SHA-256 fingerprints. Not written to openclaw.json —
    /// the gateway schema no longer accepts this field.
    /// </summary>
    [JsonIgnore]
    public List<string> TlsFingerprints { get; set; } = new();

    /// <summary>
    /// Plain-text gateway auth token (overridden by DPAPI store when present).
    /// </summary>
    [JsonPropertyName("token")]
    public string? Token { get; set; }

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    public GatewayConfig Clone() => new()
    {
        Host = Host,
        Port = Port,
        Tls = Tls,
        TlsFingerprints = TlsFingerprints.ToList(),
        Token = Token,
        Password = Password,
    };
}

public sealed class NodeConfig
{
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    /// <summary>Stable UUID for this Windows device. Generated on first run.</summary>
    [JsonPropertyName("deviceId")]
    public string? DeviceId { get; set; }

    /// <summary>Capabilities the user has enabled for this node.</summary>
    [JsonPropertyName("capabilities")]
    public Dictionary<string, bool> Capabilities { get; set; } = new();

    /// <summary>Voice Wake settings. Opt-in — disabled by default.</summary>
    [JsonPropertyName("voice")]
    public VoiceWakeConfig Voice { get; set; } = new();

    /// <summary>
    /// Phase 3 Talk Mode settings. Opt-in — disabled by default. When
    /// <c>TalkMode.Enabled</c> is true AND <see cref="VoiceWakeConfig.TriggersTalkMode"/>
    /// is also true, a wake-word trigger starts a multi-turn conversation
    /// instead of the Phase 2 single-turn flow.
    /// </summary>
    [JsonPropertyName("talkMode")]
    public TalkModeConfig TalkMode { get; set; } = new();

    /// <summary>
    /// Phase 4 Canvas host settings — controls the WebView2-backed Canvas
    /// window that renders agent-pushed UI. Enabled by default so nodes
    /// automatically advertise Canvas capability; the window is only created
    /// on first <c>canvas.present</c>.
    /// </summary>
    [JsonPropertyName("canvas")]
    public CanvasConfig Canvas { get; set; } = new();

    /// <summary>
    /// Phase 8 auto-update settings — Sparkle-format feed URL, channel,
    /// and check interval. Enabled by default so fresh installs get
    /// notified about new releases without any user action.
    /// </summary>
    [JsonPropertyName("update")]
    public UpdateConfig Update { get; set; } = new();

    /// <summary>
    /// Phase 13 Obsidian memory vault sync settings.
    /// </summary>
    [JsonPropertyName("memoryVault")]
    public MemoryVaultConfig MemoryVault { get; set; } = new();

    public NodeConfig Clone() => new()
    {
        DisplayName = DisplayName,
        DeviceId = DeviceId,
        Capabilities = new Dictionary<string, bool>(Capabilities),
        Voice = new VoiceWakeConfig
        {
            Enabled = Voice.Enabled,
            PythonPath = Voice.PythonPath,
            DetectionThreshold = Voice.DetectionThreshold,
            TriggerWords = Voice.TriggerWords.ToList(),
            MicDeviceId = Voice.MicDeviceId,
            Locale = Voice.Locale,
            Sensitivity = Voice.Sensitivity,
            TriggerChime = Voice.TriggerChime,
            SendChime = Voice.SendChime,
            PushToTalkHotkey = Voice.PushToTalkHotkey,
            PushToTalkEnabled = Voice.PushToTalkEnabled,
            TriggersTalkMode = Voice.TriggersTalkMode,
            SilenceWindowSeconds = Voice.SilenceWindowSeconds,
            TriggerOnlySilenceSeconds = Voice.TriggerOnlySilenceSeconds,
            CaptureHardStopSeconds = Voice.CaptureHardStopSeconds,
        },
        TalkMode = TalkMode.Clone(),
        Canvas = Canvas.Clone(),
        Update = Update.Clone(),
        MemoryVault = MemoryVault.Clone(),
    };
}
