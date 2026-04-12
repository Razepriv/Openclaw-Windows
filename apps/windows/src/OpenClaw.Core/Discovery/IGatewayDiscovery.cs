namespace OpenClaw.Core.Discovery;

/// <summary>
/// Abstraction over a Bonjour/mDNS browser that finds OpenClaw gateways on
/// the local network. Implementations are Windows-specific (Zeroconf /
/// Makaretu.Dns) but Core depends only on this interface so tests can use
/// fakes.
/// </summary>
public interface IGatewayDiscovery : IAsyncDisposable
{
    /// <summary>
    /// Start the browser. Safe to call multiple times — subsequent calls are
    /// no-ops once discovery is running.
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Stop the browser without disposing.</summary>
    Task StopAsync();

    /// <summary>Raised whenever a new gateway is observed on the network.</summary>
    event EventHandler<DiscoveredGateway>? Discovered;

    /// <summary>
    /// Raised when a previously observed gateway disappears (service
    /// withdrawn or TTL expired).
    /// </summary>
    event EventHandler<string>? Lost;

    /// <summary>Snapshot of currently known gateways, ordered by display name.</summary>
    IReadOnlyList<DiscoveredGateway> Current { get; }
}

/// <summary>
/// Constants that match the gateway's Bonjour advertising. Mirrors
/// <c>apps/shared/OpenClawKit/Sources/OpenClawKit/BonjourTypes.swift</c>.
/// </summary>
public static class BonjourConstants
{
    /// <summary>Service type advertised by the OpenClaw gateway.</summary>
    public const string GatewayServiceType = "_openclaw-gw._tcp";

    /// <summary>Default mDNS domain for local discovery.</summary>
    public const string LocalDomain = "local.";

    /// <summary>
    /// Wide-area domain env variable the gateway reads to advertise beyond
    /// the local link. Clients can reuse the same env for browse-side.
    /// </summary>
    public const string WideAreaDomainEnvVar = "OPENCLAW_WIDE_AREA_DOMAIN";

    /// <summary>
    /// Normalize a raw domain string into a valid mDNS domain (adds the
    /// trailing dot, collapses blank/<c>local</c> to <c>local.</c>).
    /// </summary>
    public static string NormalizeServiceDomain(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return LocalDomain;
        }

        var lower = trimmed.ToLowerInvariant();
        if (lower == "local" || lower == "local.")
        {
            return LocalDomain;
        }

        return lower.EndsWith('.') ? lower : lower + ".";
    }
}
