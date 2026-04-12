using System.Collections.Concurrent;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Discovery;
using Zeroconf;

namespace OpenClaw.Node.Discovery;

/// <summary>
/// <see cref="IGatewayDiscovery"/> backed by the <c>Zeroconf</c> NuGet package.
/// Browses for <see cref="BonjourConstants.GatewayServiceType"/> on
/// <see cref="BonjourConstants.LocalDomain"/> (plus any configured wide-area
/// domain) and surfaces results to subscribers.
///
/// Zeroconf doesn't expose a true live browser on Windows, so we poll every
/// few seconds via <see cref="ZeroconfResolver.ResolveAsync"/> and diff the
/// results against the previous snapshot to emit add/remove events.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ZeroconfGatewayDiscovery : IGatewayDiscovery
{
    /// <summary>Poll interval — Zeroconf caches results briefly, so this is cheap.</summary>
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(5);

    /// <summary>How long to wait on each ResolveAsync call before moving on.</summary>
    public static readonly TimeSpan DefaultResolveTimeout = TimeSpan.FromSeconds(3);

    private readonly ILogger<ZeroconfGatewayDiscovery> _logger;
    private readonly string _serviceType;
    private readonly TimeSpan _pollInterval;
    private readonly TimeSpan _resolveTimeout;
    private readonly ConcurrentDictionary<string, DiscoveredGateway> _known = new(StringComparer.Ordinal);

    private CancellationTokenSource? _runCts;
    private Task? _pollTask;
    private int _disposed;

    public event EventHandler<DiscoveredGateway>? Discovered;
    public event EventHandler<string>? Lost;

    public ZeroconfGatewayDiscovery(
        ILogger<ZeroconfGatewayDiscovery>? logger = null,
        TimeSpan? pollInterval = null,
        TimeSpan? resolveTimeout = null)
    {
        _logger = logger ?? NullLogger<ZeroconfGatewayDiscovery>.Instance;
        _serviceType = BonjourConstants.GatewayServiceType;
        _pollInterval = pollInterval ?? DefaultPollInterval;
        _resolveTimeout = resolveTimeout ?? DefaultResolveTimeout;
    }

    public IReadOnlyList<DiscoveredGateway> Current =>
        _known.Values.OrderBy(g => g.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_pollTask is not null) return Task.CompletedTask;
        _runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _pollTask = Task.Run(() => PollLoopAsync(_runCts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        var cts = _runCts;
        _runCts = null;
        if (cts is not null)
        {
            try { cts.Cancel(); } catch { }
        }

        var task = _pollTask;
        _pollTask = null;
        if (task is not null)
        {
            try { await task.ConfigureAwait(false); } catch { }
        }
        cts?.Dispose();
    }

    private async Task PollLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await PollOnceAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Zeroconf poll failed — will retry");
                }
                await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { /* normal */ }
    }

    private async Task PollOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<IZeroconfHost> hosts;
        try
        {
            hosts = await ZeroconfResolver.ResolveAsync(_serviceType, _resolveTimeout, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ZeroconfResolver.ResolveAsync failed");
            return;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var host in hosts)
        {
            var gateway = BuildGateway(host);
            if (gateway is null) continue;
            seen.Add(gateway.Id);

            var previous = _known.AddOrUpdate(gateway.Id, gateway, (_, _) => gateway);
            if (previous is null || !ReferenceEquals(previous, gateway))
            {
                // New instance or updated — fire Discovered.
                try { Discovered?.Invoke(this, gateway); }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Discovered subscriber threw");
                }
            }
        }

        // Remove entries that vanished.
        var toRemove = _known.Keys.Where(id => !seen.Contains(id)).ToList();
        foreach (var id in toRemove)
        {
            if (_known.TryRemove(id, out _))
            {
                try { Lost?.Invoke(this, id); }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Lost subscriber threw");
                }
            }
        }
    }

    private static DiscoveredGateway? BuildGateway(IZeroconfHost host)
    {
        try
        {
            if (host.Services.Count == 0) return null;
            var service = host.Services.Values.FirstOrDefault();
            if (service is null) return null;
            var address = host.IPAddress ?? host.IPAddresses?.FirstOrDefault();
            if (string.IsNullOrEmpty(address))
            {
                return null;
            }

            var txt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var properties in service.Properties ?? Array.Empty<IReadOnlyDictionary<string, string>>())
            {
                foreach (var (key, value) in properties)
                {
                    txt[key] = value;
                }
            }

            var displayName = host.DisplayName;
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = host.Id ?? address;
            }

            return new DiscoveredGateway
            {
                Id = host.Id ?? $"{address}:{service.Port}",
                DisplayName = displayName,
                Host = address,
                Port = service.Port,
                Tls = txt.TryGetValue("tls", out var tlsValue) &&
                      bool.TryParse(tlsValue, out var tls) && tls,
                Version = txt.GetValueOrDefault("version"),
                DeviceId = txt.GetValueOrDefault("deviceId"),
                TxtRecords = txt,
            };
        }
        catch
        {
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await StopAsync().ConfigureAwait(false);
    }
}
