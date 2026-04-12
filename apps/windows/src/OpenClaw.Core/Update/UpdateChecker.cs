using System.Net.Http;

namespace OpenClaw.Core.Update;

/// <summary>
/// Concrete <see cref="IUpdateChecker"/> that fetches an appcast over
/// HTTP using a pluggable feed provider. Defaults to a real
/// <see cref="HttpClient"/>; tests inject a fake that returns canned
/// XML strings.
/// </summary>
public sealed class UpdateChecker : IUpdateChecker
{
    /// <summary>Signature for the feed provider injected by tests.</summary>
    public delegate Task<string> FeedProvider(string feedUrl, CancellationToken cancellationToken);

    private readonly FeedProvider _feedProvider;

    /// <summary>Construct with a real <see cref="HttpClient"/>-backed provider.</summary>
    public UpdateChecker() : this(DefaultFeedProvider) { }

    /// <summary>Construct with an injected provider (used by tests).</summary>
    public UpdateChecker(FeedProvider feedProvider)
    {
        _feedProvider = feedProvider ?? throw new ArgumentNullException(nameof(feedProvider));
    }

    public async Task<UpdateCheckResult> CheckAsync(
        string feedUrl,
        Version currentVersion,
        string channel = "stable",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(currentVersion);
        if (string.IsNullOrWhiteSpace(feedUrl))
        {
            return UpdateCheckResult.Failure(currentVersion, channel, "BAD_FEED_URL", "feedUrl is required");
        }
        if (string.IsNullOrEmpty(channel)) channel = "stable";

        string xml;
        try
        {
            xml = await _feedProvider(feedUrl, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return UpdateCheckResult.Failure(currentVersion, channel, "TRANSPORT", ex.Message);
        }

        Appcast appcast;
        try
        {
            appcast = AppcastReader.Parse(xml);
        }
        catch (AppcastFormatException ex)
        {
            return UpdateCheckResult.Failure(currentVersion, channel, "FORMAT", ex.Message);
        }

        var latest = appcast.LatestForChannel(channel);
        if (latest is null)
        {
            return UpdateCheckResult.NoItems(currentVersion, channel);
        }

        if (IsNewer(latest, currentVersion))
        {
            return UpdateCheckResult.Available(currentVersion, channel, latest);
        }
        return UpdateCheckResult.UpToDate(currentVersion, channel, latest);
    }

    /// <summary>
    /// Return true when <paramref name="candidate"/> represents a strictly
    /// newer version than <paramref name="current"/>. Uses the parsed
    /// <see cref="AppcastItem.ParsedVersion"/> when available, otherwise
    /// falls back to an ordinal string compare of the raw
    /// <see cref="AppcastItem.Version"/>. Public so unit tests can cover
    /// every branch without building a full feed.
    /// </summary>
    public static bool IsNewer(AppcastItem candidate, Version current)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(current);
        if (candidate.ParsedVersion is not null)
        {
            return candidate.ParsedVersion > current;
        }
        if (string.IsNullOrEmpty(candidate.Version)) return false;
        return StringComparer.OrdinalIgnoreCase.Compare(candidate.Version, current.ToString()) > 0;
    }

    private static async Task<string> DefaultFeedProvider(string feedUrl, CancellationToken cancellationToken)
    {
        // Scoped HttpClient is intentional — update checks are rare and
        // we don't want to leak a long-lived handle. The socket is
        // disposed as soon as the fetch completes.
        using var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OpenClawWindows/1.0 (+https://openclaw.ai)");
        return await client.GetStringAsync(feedUrl, cancellationToken).ConfigureAwait(false);
    }
}
