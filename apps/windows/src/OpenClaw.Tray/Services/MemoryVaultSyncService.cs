using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Memory;

namespace OpenClaw.Tray.Services;

/// <summary>
/// Phase 14 background loop that periodically pulls the dream diary
/// from the gateway and writes Obsidian-compatible daily notes to the
/// configured vault path. Respects <see cref="MemoryVaultConfig"/>:
/// only runs when <c>Enabled=true</c>, re-reads the config each
/// iteration so changes take effect without a restart.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MemoryVaultSyncService : IDisposable
{
    private readonly ConfigStore _configStore;
    private readonly IMemoryVaultClient _client;
    private readonly ILogger<MemoryVaultSyncService> _logger;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private bool _disposed;

    public MemoryVaultSyncService(
        ConfigStore configStore,
        IMemoryVaultClient client,
        ILogger<MemoryVaultSyncService> logger)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public VaultSyncResult? LastResult { get; private set; }

    public event EventHandler<VaultSyncResult>? SyncCompleted;

    public void Start()
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _cts = null;
        _loop = null;
    }

    /// <summary>One-shot sync for the "Sync Memory Now" tray button.</summary>
    public async Task<VaultSyncResult> SyncNowAsync(CancellationToken cancellationToken = default)
    {
        var config = LoadVaultConfig();
        var syncer = new MemoryVaultSyncer(_client, config.VaultPath);
        var result = await syncer.SyncAsync(cancellationToken).ConfigureAwait(false);
        LastResult = result;
        try { SyncCompleted?.Invoke(this, result); } catch { }
        return result;
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        // Initial grace period so the gateway connection is up.
        try { await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }

        while (!cancellationToken.IsCancellationRequested)
        {
            var config = LoadVaultConfig();
            if (config.Enabled)
            {
                try
                {
                    await SyncNowAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Background vault sync failed");
                }
            }

            var interval = TimeSpan.FromMinutes(Math.Max(5, config.SyncIntervalMinutes));
            try { await Task.Delay(interval, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    private MemoryVaultConfig LoadVaultConfig()
    {
        try
        {
            var cfg = _configStore.Load().Node.MemoryVault;
            cfg.Normalize();
            return cfg;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load vault config; using defaults");
            var fallback = new MemoryVaultConfig();
            fallback.Normalize();
            return fallback;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
