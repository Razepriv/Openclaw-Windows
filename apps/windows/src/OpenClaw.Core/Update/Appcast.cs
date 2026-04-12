namespace OpenClaw.Core.Update;

/// <summary>
/// Parsed view of a Sparkle-format <c>appcast.xml</c> feed. The Windows
/// app reuses the same feed as <c>apps/macos</c> so a single release
/// pipeline serves both platforms.
/// </summary>
public sealed class Appcast
{
    public string? Title { get; init; }
    public string? Link { get; init; }
    public string? Description { get; init; }
    public string? Language { get; init; }
    public required IReadOnlyList<AppcastItem> Items { get; init; }

    /// <summary>
    /// Return items filtered to <paramref name="channel"/>. Items with an
    /// empty / missing <c>sparkle:channel</c> are treated as the "stable"
    /// channel so callers on stable don't need any per-item tag.
    /// </summary>
    public IReadOnlyList<AppcastItem> ItemsForChannel(string channel)
    {
        if (string.IsNullOrEmpty(channel)) return Items;
        return Items
            .Where(i => string.IsNullOrEmpty(i.Channel)
                ? string.Equals(channel, "stable", StringComparison.OrdinalIgnoreCase)
                : string.Equals(i.Channel, channel, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// Returns the newest item in the given channel by parsed
    /// <see cref="AppcastItem.Version"/>, or null if the channel has
    /// no items.
    /// </summary>
    public AppcastItem? LatestForChannel(string channel)
    {
        var items = ItemsForChannel(channel);
        if (items.Count == 0) return null;
        return items
            .Where(i => i.ParsedVersion is not null)
            .OrderByDescending(i => i.ParsedVersion!)
            .FirstOrDefault()
            ?? items[0];
    }
}

/// <summary>
/// A single <c>&lt;item&gt;</c> from an appcast. Captures the subset of
/// Sparkle-defined fields the Windows updater needs: version, channel,
/// release-notes, publish date, and the <c>&lt;enclosure&gt;</c> download
/// metadata. Unknown extensions are stored in <see cref="RawXml"/>.
/// </summary>
public sealed class AppcastItem
{
    /// <summary>
    /// Version string as the feed authored it (<c>sparkle:version</c>).
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// Parsed semantic version. Null when <see cref="Version"/> doesn't
    /// parse — update-checker logic falls back to string compare in that
    /// case.
    /// </summary>
    public Version? ParsedVersion { get; init; }

    /// <summary>User-facing display version; defaults to <see cref="Version"/>.</summary>
    public string? ShortVersion { get; init; }

    /// <summary>
    /// Channel tag — <c>stable</c>, <c>beta</c>, <c>dev</c>, etc. Null /
    /// empty means "stable".
    /// </summary>
    public string? Channel { get; init; }

    /// <summary>Optional feed-provided title (e.g. "Version 2026.4.11").</summary>
    public string? Title { get; init; }

    /// <summary>HTML release notes (rendered inline in the UI).</summary>
    public string? ReleaseNotesHtml { get; init; }

    /// <summary>URL of a longer HTML release-notes document.</summary>
    public string? ReleaseNotesUrl { get; init; }

    /// <summary>Publish date as the feed authored it.</summary>
    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>Absolute URL of the downloadable artifact (MSI, zip, etc.).</summary>
    public string? DownloadUrl { get; init; }

    /// <summary>Artifact size in bytes (from the enclosure <c>length</c>).</summary>
    public long? DownloadLength { get; init; }

    /// <summary>MIME type (from the enclosure <c>type</c>).</summary>
    public string? DownloadMimeType { get; init; }

    /// <summary>
    /// Expected SHA-256 hex digest of the downloaded artifact. Populated
    /// from the Sparkle <c>sparkle:sha256</c> attribute when present. The
    /// downloader verifies this before marking the update as staged.
    /// </summary>
    public string? Sha256 { get; init; }

    /// <summary>Optional DSA/Ed signature strings for Sparkle compat — unused on Windows.</summary>
    public string? DsaSignature { get; init; }
    public string? EdSignature { get; init; }

    /// <summary>Minimum Windows version required ("10.0.17763.0" style) if specified.</summary>
    public string? MinimumSystemVersion { get; init; }

    /// <summary>Raw XML fragment for the item, preserved for forward-compat.</summary>
    public string? RawXml { get; init; }
}
