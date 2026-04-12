using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace OpenClaw.Core.Remote;

/// <summary>
/// Concrete <see cref="ISshTunnelManager"/> that shells out to
/// <c>ssh.exe</c> and tracks the resulting <see cref="Process"/>. Uses a
/// pluggable process-launcher callback so unit tests can feed in a fake
/// that records launches without spawning a real subprocess.
/// </summary>
public sealed class SshTunnelManager : ISshTunnelManager, IDisposable
{
    /// <summary>
    /// Default file paths to probe for the OpenSSH client, in precedence
    /// order. Windows 10+ ships the OpenSSH client as an optional feature
    /// at <c>%SystemRoot%\System32\OpenSSH\ssh.exe</c>.
    /// </summary>
    public static IReadOnlyList<string> DefaultProbePaths { get; } = new[]
    {
        @"%SystemRoot%\System32\OpenSSH\ssh.exe",
        @"%ProgramFiles%\Git\usr\bin\ssh.exe",
        @"%ProgramFiles(x86)%\Git\usr\bin\ssh.exe",
    };

    /// <summary>Signature of the launcher injected by tests.</summary>
    public delegate ITunnelProcess Launcher(string executable, IReadOnlyList<string> arguments);

    /// <summary>
    /// Opaque handle over the child process so tests can fake exit
    /// signals without touching <see cref="Process"/>.
    /// </summary>
    public interface ITunnelProcess : IDisposable
    {
        int Id { get; }
        bool HasExited { get; }
        Task<int> WaitForExitAsync(CancellationToken cancellationToken);
        void Kill();
    }

    private readonly Launcher _launcher;
    private readonly Func<string?> _executableResolver;
    private readonly ILogger<SshTunnelManager> _logger;
    private readonly object _lock = new();

    private SshTunnelOptions? _options;
    private ITunnelProcess? _process;
    private SshTunnelState _state = SshTunnelState.Disconnected;
    private DateTimeOffset? _startedAt;
    private string? _lastError;
    private int _restartCount;
    private bool _disposed;

    public SshTunnelManager(ILogger<SshTunnelManager>? logger = null)
        : this(DefaultExecutableResolver, DefaultLauncher, logger)
    {
    }

    public SshTunnelManager(
        Func<string?> executableResolver,
        Launcher launcher,
        ILogger<SshTunnelManager>? logger = null)
    {
        _executableResolver = executableResolver ?? throw new ArgumentNullException(nameof(executableResolver));
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        _logger = logger ?? NullLogger<SshTunnelManager>.Instance;
    }

    public SshTunnelState State
    {
        get { lock (_lock) return _state; }
    }

    public string? ResolveExecutable() => _executableResolver();

    public Task<SshTunnelSnapshot> StartAsync(SshTunnelOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var executable = _executableResolver();
        if (string.IsNullOrEmpty(executable))
        {
            lock (_lock)
            {
                _state = SshTunnelState.Failed;
                _lastError = "ssh.exe was not found on PATH or in the default install location";
                return Task.FromResult(GetSnapshotUnlocked());
            }
        }

        ITunnelProcess proc;
        try
        {
            proc = _launcher(executable, options.BuildArguments());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to launch ssh.exe for tunnel {Target}", options.SshHost);
            lock (_lock)
            {
                _state = SshTunnelState.Failed;
                _lastError = ex.Message;
                return Task.FromResult(GetSnapshotUnlocked());
            }
        }

        lock (_lock)
        {
            _options = options.Clone();
            _process = proc;
            _state = SshTunnelState.Running;
            _startedAt = DateTimeOffset.UtcNow;
            _lastError = null;
            _restartCount = 0;
        }

        // Fire-and-forget task to observe the process and update state.
        _ = Task.Run(async () =>
        {
            try
            {
                var exitCode = await proc.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                lock (_lock)
                {
                    if (_process == proc)
                    {
                        _state = exitCode == 0 ? SshTunnelState.Stopped : SshTunnelState.Failed;
                        _lastError = exitCode == 0 ? null : $"ssh.exe exited with code {exitCode}";
                    }
                }
            }
            catch (Exception ex)
            {
                lock (_lock)
                {
                    if (_process == proc)
                    {
                        _state = SshTunnelState.Failed;
                        _lastError = ex.Message;
                    }
                }
            }
        });

        return Task.FromResult(GetSnapshot());
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        ITunnelProcess? toKill;
        lock (_lock)
        {
            toKill = _process;
            _process = null;
            _state = SshTunnelState.Stopped;
        }
        if (toKill is null) return Task.CompletedTask;
        try
        {
            if (!toKill.HasExited)
            {
                toKill.Kill();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to kill SSH tunnel process");
        }
        finally
        {
            toKill.Dispose();
        }
        return Task.CompletedTask;
    }

    public SshTunnelSnapshot GetSnapshot()
    {
        lock (_lock) return GetSnapshotUnlocked();
    }

    private SshTunnelSnapshot GetSnapshotUnlocked()
    {
        return new SshTunnelSnapshot
        {
            State = _state,
            Options = _options?.Clone(),
            ProcessId = _process?.Id,
            StartedAt = _startedAt,
            LastError = _lastError,
            RestartCount = _restartCount,
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { StopAsync().GetAwaiter().GetResult(); } catch { /* best-effort */ }
    }

    // ---- Default subprocess backend -----------------------------------------

    internal static string? DefaultExecutableResolver()
    {
        var pathValue = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathValue))
        {
            foreach (var dir in pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim(), "ssh.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch { /* skip malformed entry */ }
            }
        }
        foreach (var raw in DefaultProbePaths)
        {
            try
            {
                var expanded = Environment.ExpandEnvironmentVariables(raw);
                if (File.Exists(expanded)) return expanded;
            }
            catch { /* skip */ }
        }
        return null;
    }

    internal static ITunnelProcess DefaultLauncher(string executable, IReadOnlyList<string> arguments)
    {
        var process = new Process();
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }
        process.StartInfo = startInfo;
        if (!process.Start())
        {
            process.Dispose();
            throw new InvalidOperationException("Process.Start returned false for ssh.exe");
        }
        return new RealTunnelProcess(process);
    }

    private sealed class RealTunnelProcess : ITunnelProcess
    {
        private readonly Process _process;
        public RealTunnelProcess(Process process) { _process = process; }
        public int Id => _process.Id;
        public bool HasExited => _process.HasExited;
        public async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
        {
            await _process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return _process.ExitCode;
        }
        public void Kill()
        {
            try { _process.Kill(entireProcessTree: true); } catch { /* best-effort */ }
        }
        public void Dispose() => _process.Dispose();
    }
}
