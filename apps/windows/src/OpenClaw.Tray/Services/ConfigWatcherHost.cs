using System.Runtime.Versioning;
using OpenClaw.Core.Config;

namespace OpenClaw.Tray.Services;

/// <summary>
/// Thin lifetime wrapper around <see cref="ConfigWatcher"/> so the DI container
/// can control start/stop from <c>App.xaml.cs</c> without the watcher starting
/// itself on construction.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ConfigWatcherHost : IDisposable
{
    private readonly ConfigWatcher _watcher;
    private bool _started;
    private bool _disposed;

    public ConfigWatcherHost(ConfigWatcher watcher)
    {
        _watcher = watcher ?? throw new ArgumentNullException(nameof(watcher));
    }

    public void Start()
    {
        if (_started || _disposed) return;
        _watcher.Start();
        _started = true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_started)
        {
            try { _watcher.Stop(); } catch { }
        }
    }
}
