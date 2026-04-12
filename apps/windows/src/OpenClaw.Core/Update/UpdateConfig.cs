using System.Text.Json.Serialization;

namespace OpenClaw.Core.Update;

/// <summary>
/// Phase 8 persisted auto-update settings. Lives on
/// <c>OpenClawConfig.Node.Update</c>. Defaults are chosen so a fresh
/// install on the stable channel automatically gets update checks on
/// startup and every 6 hours after that.
/// </summary>
public sealed class UpdateConfig
{
    /// <summary>If false, no automatic checks happen; the menu can still trigger manual checks.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>URL of the Sparkle-format appcast feed.</summary>
    [JsonPropertyName("feedUrl")]
    public string FeedUrl { get; set; } = "https://openclaw.ai/appcast-windows.xml";

    /// <summary>Channel tag — "stable", "beta", or "dev".</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; set; } = "stable";

    /// <summary>Minimum interval between automatic checks, in hours.</summary>
    [JsonPropertyName("checkIntervalHours")]
    public double CheckIntervalHours { get; set; } = 6.0;

    /// <summary>
    /// True if the user prefers to be notified but not auto-install. Phase
    /// 8 only surfaces notifications; the install path lands in a later
    /// phase, so this flag is informational until then.
    /// </summary>
    [JsonPropertyName("notifyOnly")]
    public bool NotifyOnly { get; set; } = true;

    /// <summary>
    /// Most recent version the user acknowledged via "Later" in the
    /// update notification window. Suppresses repeat notifications for
    /// the same release without disabling the feature entirely.
    /// </summary>
    [JsonPropertyName("skippedVersion")]
    public string? SkippedVersion { get; set; }

    public UpdateConfig Clone() => new()
    {
        Enabled = Enabled,
        FeedUrl = FeedUrl,
        Channel = Channel,
        CheckIntervalHours = CheckIntervalHours,
        NotifyOnly = NotifyOnly,
        SkippedVersion = SkippedVersion,
    };

    /// <summary>Clamp values into sensible ranges — called on load/save.</summary>
    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(FeedUrl)) FeedUrl = "https://openclaw.ai/appcast-windows.xml";
        if (string.IsNullOrWhiteSpace(Channel)) Channel = "stable";
        if (CheckIntervalHours < 0.5) CheckIntervalHours = 0.5;
        if (CheckIntervalHours > 168) CheckIntervalHours = 168;
    }
}
