using System.Text.Json.Serialization;

namespace OpenClaw.Core.Canvas;

/// <summary>
/// Persisted Canvas host settings. Stored under
/// <c>NodeConfig.Canvas</c> in <c>~/.openclaw/openclaw.json</c>.
/// </summary>
public sealed class CanvasConfig
{
    /// <summary>Whether this Windows node advertises Canvas capability.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>Window width in device-independent pixels.</summary>
    [JsonPropertyName("width")]
    public int Width { get; set; } = 1280;

    /// <summary>Window height in device-independent pixels.</summary>
    [JsonPropertyName("height")]
    public int Height { get; set; } = 800;

    /// <summary>
    /// Whether the Canvas window should stay on top of other windows while
    /// visible. Defaults to false to avoid getting in the way.
    /// </summary>
    [JsonPropertyName("topmost")]
    public bool Topmost { get; set; }

    /// <summary>
    /// Optional URL allow-list. When non-empty, <c>canvas.navigate</c>
    /// refuses to load URLs that don't match any entry. Supports exact
    /// hostnames, wildcards (<c>*.example.com</c>), and schemes.
    /// </summary>
    [JsonPropertyName("allowedUrlPatterns")]
    public List<string> AllowedUrlPatterns { get; set; } = new();

    /// <summary>Home URL loaded when the window is first shown.</summary>
    [JsonPropertyName("homeUrl")]
    public string? HomeUrl { get; set; }

    public void Normalize()
    {
        if (Width < 320) Width = 320;
        if (Width > 7680) Width = 7680;
        if (Height < 240) Height = 240;
        if (Height > 4320) Height = 4320;
    }

    public CanvasConfig Clone() => new()
    {
        Enabled = Enabled,
        Width = Width,
        Height = Height,
        Topmost = Topmost,
        AllowedUrlPatterns = AllowedUrlPatterns.ToList(),
        HomeUrl = HomeUrl,
    };

    /// <summary>
    /// Returns <c>true</c> if the supplied URL is allowed by
    /// <see cref="AllowedUrlPatterns"/>. An empty allow-list means all URLs
    /// are permitted (users can opt in to strict filtering by adding entries).
    /// </summary>
    public bool IsUrlAllowed(Uri uri)
    {
        if (AllowedUrlPatterns.Count == 0) return true;
        var host = uri.Host.ToLowerInvariant();
        var scheme = uri.Scheme.ToLowerInvariant();

        foreach (var raw in AllowedUrlPatterns)
        {
            var pattern = raw.Trim().ToLowerInvariant();
            if (pattern.Length == 0) continue;

            // Scheme-only pattern (e.g. "https:")
            if (pattern.EndsWith(':') && scheme + ":" == pattern)
            {
                return true;
            }

            // Wildcard host (e.g. "*.example.com")
            if (pattern.StartsWith("*.", StringComparison.Ordinal))
            {
                var suffix = pattern[1..]; // includes leading '.'
                if (host.EndsWith(suffix, StringComparison.Ordinal))
                {
                    return true;
                }
                continue;
            }

            // Exact host
            if (host == pattern) return true;

            // Full-URL prefix (e.g. "https://foo.com/bar")
            if (pattern.Contains("://", StringComparison.Ordinal) &&
                uri.ToString().ToLowerInvariant().StartsWith(pattern, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
