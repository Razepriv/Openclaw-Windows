using System.Text.Json.Serialization;

namespace OpenClaw.Core.Voice;

/// <summary>
/// Persisted Voice Wake settings, serialized as part of
/// <c>OpenClawConfig.NodeConfig</c>. Opt-in by default: when <see cref="Enabled"/>
/// is <c>false</c>, no microphone is ever opened and no wake-word engine is started.
/// </summary>
public sealed class VoiceWakeConfig
{
    /// <summary>Master switch. Disabled by default so fresh installs never touch the mic.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    /// <summary>
    /// Path to the Python 3 interpreter used to run the OpenWakeWord bridge
    /// (<c>scripts/openclaw-wakeword.py</c>). Default <c>python</c> — the first
    /// interpreter found on <c>PATH</c>. Users with a dedicated venv should
    /// point this at that venv's <c>python.exe</c>.
    /// </summary>
    [JsonPropertyName("pythonPath")]
    public string PythonPath { get; set; } = "python";

    /// <summary>
    /// OpenWakeWord activation threshold in <c>[0, 1]</c>. Higher = fewer false
    /// positives but also fewer true positives. Default 0.5 matches the
    /// <c>openwakeword</c> package recommendation.
    /// </summary>
    [JsonPropertyName("detectionThreshold")]
    public double DetectionThreshold { get; set; } = 0.5;

    /// <summary>Wake words to listen for. Default: the built-in <c>jarvis</c> keyword.</summary>
    [JsonPropertyName("triggerWords")]
    public List<string> TriggerWords { get; set; } = new() { "jarvis" };

    /// <summary>Mic device id (null = default capture device).</summary>
    [JsonPropertyName("micDeviceId")]
    public string? MicDeviceId { get; set; }

    /// <summary>BCP-47 locale used by the post-trigger speech recognizer. Default <c>en-US</c>.</summary>
    [JsonPropertyName("locale")]
    public string Locale { get; set; } = "en-US";

    /// <summary>
    /// 0..1 wake-word sensitivity. Kept for config compatibility with the
    /// Phase 2 prototype; the OpenWakeWord bridge now uses
    /// <see cref="DetectionThreshold"/> instead. Clamped on load.
    /// </summary>
    [JsonPropertyName("sensitivity")]
    public double Sensitivity { get; set; } = 0.5;

    /// <summary>Chime played when the wake word triggers.</summary>
    [JsonPropertyName("triggerChime")]
    public VoiceWakeChime TriggerChime { get; set; } = VoiceWakeChime.Subtle;

    /// <summary>Chime played when the captured utterance is forwarded to the gateway.</summary>
    [JsonPropertyName("sendChime")]
    public VoiceWakeChime SendChime { get; set; } = VoiceWakeChime.None;

    /// <summary>Hotkey chord for push-to-talk (default: Right Alt).</summary>
    [JsonPropertyName("pushToTalkHotkey")]
    public string PushToTalkHotkey { get; set; } = "RAlt";

    /// <summary>Whether the push-to-talk hotkey is enabled.</summary>
    [JsonPropertyName("pushToTalkEnabled")]
    public bool PushToTalkEnabled { get; set; } = true;

    /// <summary>
    /// Reserved for Phase 3 (Talk Mode). Stored on disk but not acted on in Phase 2.
    /// When true, a wake trigger will hand off to the Talk Mode controller instead
    /// of forwarding a single transcript.
    /// </summary>
    [JsonPropertyName("triggersTalkMode")]
    public bool TriggersTalkMode { get; set; }

    /// <summary>
    /// Silence window (seconds) used by the post-trigger capture to decide when
    /// the user is done speaking. Ported from the macOS VoiceWakeRuntime tunable.
    /// </summary>
    [JsonPropertyName("silenceWindowSeconds")]
    public double SilenceWindowSeconds { get; set; } = 2.0;

    /// <summary>
    /// Silence window when only the wake word was heard and no follow-up speech arrived.
    /// Longer than <see cref="SilenceWindowSeconds"/> to give the user time to think.
    /// </summary>
    [JsonPropertyName("triggerOnlySilenceSeconds")]
    public double TriggerOnlySilenceSeconds { get; set; } = 5.0;

    /// <summary>
    /// Hard cap on a single capture session. Prevents runaway sessions.
    /// Matches the macOS <c>captureHardStop</c> default.
    /// </summary>
    [JsonPropertyName("captureHardStopSeconds")]
    public double CaptureHardStopSeconds { get; set; } = 120.0;

    /// <summary>
    /// Normalize out-of-range or malformed values. Clamps sensitivity, ensures
    /// silence windows are positive, and ensures the trigger words list is non-empty.
    /// </summary>
    public void Normalize()
    {
        if (Sensitivity < 0.0) Sensitivity = 0.0;
        if (Sensitivity > 1.0) Sensitivity = 1.0;
        if (DetectionThreshold < 0.0) DetectionThreshold = 0.0;
        if (DetectionThreshold > 1.0) DetectionThreshold = 1.0;
        if (SilenceWindowSeconds <= 0) SilenceWindowSeconds = 2.0;
        if (TriggerOnlySilenceSeconds <= 0) TriggerOnlySilenceSeconds = 5.0;
        if (CaptureHardStopSeconds <= 0) CaptureHardStopSeconds = 120.0;
        if (TriggerWords.Count == 0) TriggerWords.Add("jarvis");
        if (string.IsNullOrWhiteSpace(Locale)) Locale = "en-US";
        if (string.IsNullOrWhiteSpace(PushToTalkHotkey)) PushToTalkHotkey = "RAlt";
        if (string.IsNullOrWhiteSpace(PythonPath)) PythonPath = "python";
    }
}
