using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Update;

namespace OpenClaw.Tray.Services;

/// <summary>
/// Phase 8 long-lived service that runs an initial update check on
/// startup and then polls <see cref="IUpdateChecker"/> on the
/// <c>UpdateConfig.CheckIntervalHours</c> cadence. Raises
/// <see cref="UpdateAvailable"/> so the tray can pop the notification
/// window; never blocks the UI thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UpdateService : IDisposable
{
    private readonly ConfigStore _configStore;
    private readonly IUpdateChecker _checker;
    private readonly ILogger<UpdateService> _logger;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private bool _disposed;

    public UpdateService(
        ConfigStore configStore,
        IUpdateChecker checker,
        ILogger<UpdateService> logger)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _checker = checker ?? throw new ArgumentNullException(nameof(checker));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Last completed result (or null if never run).</summary>
    public UpdateCheckResult? LastResult { get; private set; }

    /// <summary>Raised whenever a check completes and an update is available.</summary>
    public event EventHandler<UpdateCheckResult>? UpdateAvailable;

    /// <summary>Raised whenever a check completes, regardless of outcome.</summary>
    public event EventHandler<UpdateCheckResult>? CheckCompleted;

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

    /// <summary>Trigger an out-of-band check (used by the tray "Check now" menu).</summary>
    public async Task<UpdateCheckResult> CheckNowAsync(CancellationToken cancellationToken = default)
    {
        var config = LoadUpdateConfig();
        var current = ResolveCurrentVersion();
        var result = await _checker.CheckAsync(config.FeedUrl, current, config.Channel, cancellationToken).ConfigureAwait(false);
        HandleResult(result);
        return result;
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        // Initial check on startup, after a small grace period so the tray
        // UI is up before we start talking to the network.
        try { await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }

        while (!cancellationToken.IsCancellationRequested)
        {
            var config = LoadUpdateConfig();
            if (config.Enabled)
            {
                try
                {
                    await CheckNowAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Automatic update check failed");
                }
            }

            // Delay before the next check. Re-read the interval every loop
            // so the user can tighten/loosen it from Settings without a
            // restart.
            var interval = TimeSpan.FromHours(Math.Max(0.5, config.CheckIntervalHours));
            try { await Task.Delay(interval, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    private UpdateConfig LoadUpdateConfig()
    {
        try
        {
            var cfg = _configStore.Load().Node.Update;
            cfg.Normalize();
            return cfg;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load update config; using defaults");
            var fallback = new UpdateConfig();
            fallback.Normalize();
            return fallback;
        }
    }

    private static Version ResolveCurrentVersion()
    {
        var asm = typeof(UpdateService).Assembly;
        var attr = asm.GetName().Version;
        return attr ?? new Version(0, 0, 0, 0);
    }

    private void HandleResult(UpdateCheckResult result)
    {
        LastResult = result;
        try { CheckCompleted?.Invoke(this, result); }
        catch (Exception ex) { _logger.LogWarning(ex, "CheckCompleted subscriber threw"); }

        if (result.IsUpdateAvailable && result.LatestItem is not null)
        {
            // Suppress repeat notifications when the user has already
            // clicked "Skip this version" on the notification window.
            var config = LoadUpdateConfig();
            if (!string.IsNullOrEmpty(config.SkippedVersion)
                && string.Equals(config.SkippedVersion, result.LatestItem.Version, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Skipping repeat notification for {Version}", result.LatestItem.Version);
                return;
            }
            try { UpdateAvailable?.Invoke(this, result); }
            catch (Exception ex) { _logger.LogWarning(ex, "UpdateAvailable subscriber threw"); }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}
