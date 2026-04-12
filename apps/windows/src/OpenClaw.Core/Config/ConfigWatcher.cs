using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace OpenClaw.Core.Config;

/// <summary>
/// Watches the OpenClaw config file for changes and fires a debounced
/// <see cref="Changed"/> event with a freshly loaded <see cref="OpenClawConfig"/>.
/// Multiple IO events within <see cref="DebounceWindow"/> collapse into a
/// single fired event — this matches the coalescing behavior in the Swift
/// <c>CoalescingFSEventsWatcher</c> used by the macOS app.
/// </summary>
public sealed class ConfigWatcher : IDisposable
{
    /// <summary>Coalescing window. IO events within this interval are collapsed.</summary>
    public static readonly TimeSpan DebounceWindow = TimeSpan.FromMilliseconds(250);

    private readonly ConfigStore _store;
    private readonly ILogger<ConfigWatcher> _logger;
    private readonly FileSystemWatcher _watcher;
    private readonly object _gate = new();
    private Timer? _debounceTimer;
    private bool _disposed;

    public event EventHandler<ConfigChangedEventArgs>? Changed;
    public event EventHandler<ConfigErrorEventArgs>? Error;

    public ConfigWatcher(ConfigStore store, ILogger<ConfigWatcher>? logger = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _logger = logger ?? NullLogger<ConfigWatcher>.Instance;

        var dir = System.IO.Path.GetDirectoryName(store.FilePath) ?? ConfigStore.DefaultDirectory;
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _watcher = new FileSystemWatcher(dir, System.IO.Path.GetFileName(store.FilePath) ?? "openclaw.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName | NotifyFilters.Size,
            IncludeSubdirectories = false,
        };
        _watcher.Changed += OnFsEvent;
        _watcher.Created += OnFsEvent;
        _watcher.Renamed += OnFsEvent;
        _watcher.Error += OnFsError;
    }

    /// <summary>Begin emitting <see cref="Changed"/> events.</summary>
    public void Start()
    {
        _watcher.EnableRaisingEvents = true;
        _logger.LogInformation("Config watcher started on {Path}", _store.FilePath);
    }

    /// <summary>Stop emitting events without disposing.</summary>
    public void Stop()
    {
        _watcher.EnableRaisingEvents = false;
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e)
    {
        lock (_gate)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(OnDebounceElapsed, null, DebounceWindow, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnDebounceElapsed(object? _)
    {
        try
        {
            var config = _store.Load();
            Changed?.Invoke(this, new ConfigChangedEventArgs(config));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to reload config after FS event");
            Error?.Invoke(this, new ConfigErrorEventArgs(ex));
        }
    }

    private void OnFsError(object sender, ErrorEventArgs e)
    {
        var ex = e.GetException();
        _logger.LogWarning(ex, "FileSystemWatcher error");
        Error?.Invoke(this, new ConfigErrorEventArgs(ex));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_gate)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= OnFsEvent;
        _watcher.Created -= OnFsEvent;
        _watcher.Renamed -= OnFsEvent;
        _watcher.Error -= OnFsError;
        _watcher.Dispose();
    }
}

public sealed class ConfigChangedEventArgs : EventArgs
{
    public ConfigChangedEventArgs(OpenClawConfig config) => Config = config;
    public OpenClawConfig Config { get; }
}

public sealed class ConfigErrorEventArgs : EventArgs
{
    public ConfigErrorEventArgs(Exception exception) => Exception = exception;
    public Exception Exception { get; }
}
