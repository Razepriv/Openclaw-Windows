using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace OpenClaw.Node.Voice;

/// <summary>
/// Concrete <see cref="IWakeWordBridge"/> that launches the OpenClaw Python
/// wake-word script (<c>scripts/openclaw-wakeword.py</c>) as a subprocess and
/// forwards PCM frames + detection JSON lines across stdio.
///
/// The Python side is expected to be installed by the user with
/// <c>pip install openwakeword</c>. If Python is missing or the package is
/// not installed, <see cref="Start"/> throws and the coordinator surfaces the
/// failure in the tray tooltip — same graceful degradation Porcupine had for
/// a missing access key in the Phase 2 prototype.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class PythonWakeWordBridge : IWakeWordBridge
{
    private readonly string _pythonPath;
    private readonly string _scriptPath;
    private readonly IReadOnlyList<string> _keywords;
    private readonly double _threshold;
    private readonly ILogger<PythonWakeWordBridge> _logger;

    private Process? _process;
    private Task? _stdoutReaderTask;
    private Task? _stderrReaderTask;
    private readonly ManualResetEventSlim _readyEvent = new(false);
    private int _disposed;

    public event EventHandler? Ready;
    public event EventHandler<WakeWordDetection>? Detected;
    public event EventHandler<string>? Failed;

    public bool IsReady => _readyEvent.IsSet;

    public PythonWakeWordBridge(
        string pythonPath,
        string scriptPath,
        IReadOnlyList<string> keywords,
        double threshold,
        ILogger<PythonWakeWordBridge>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pythonPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptPath);
        ArgumentNullException.ThrowIfNull(keywords);
        if (keywords.Count == 0)
        {
            throw new ArgumentException("at least one keyword required", nameof(keywords));
        }

        _pythonPath = pythonPath;
        _scriptPath = scriptPath;
        _keywords = keywords;
        _threshold = Math.Clamp(threshold, 0.0, 1.0);
        _logger = logger ?? NullLogger<PythonWakeWordBridge>.Instance;
    }

    public void Start()
    {
        if (_process is not null) throw new InvalidOperationException("bridge already started");
        if (!File.Exists(_scriptPath))
        {
            throw new FileNotFoundException(
                $"OpenWakeWord bridge script not found: {_scriptPath}", _scriptPath);
        }

        var psi = new ProcessStartInfo
        {
            FileName = _pythonPath,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(_scriptPath);
        psi.ArgumentList.Add("--threshold");
        psi.ArgumentList.Add(_threshold.ToString(System.Globalization.CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("--keywords");
        foreach (var kw in _keywords)
        {
            psi.ArgumentList.Add(kw);
        }

        var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Failed to launch Python wake-word bridge at '{_pythonPath}': {ex.Message}. " +
                "Install Python 3.9+ and run `pip install openwakeword`.", ex);
        }

        _process = process;
        _stdoutReaderTask = Task.Run(ReadStdoutLoop);
        _stderrReaderTask = Task.Run(ReadStderrLoop);
        _logger.LogInformation("Python wake-word bridge started: {Python} {Script}", _pythonPath, _scriptPath);
    }

    public void SendFrame(short[] pcm16)
    {
        ArgumentNullException.ThrowIfNull(pcm16);
        if (_process is null || _process.HasExited) return;
        if (!_readyEvent.IsSet) return; // drop until Python reports ready

        try
        {
            var bytes = new byte[pcm16.Length * 2];
            Buffer.BlockCopy(pcm16, 0, bytes, 0, bytes.Length);
            var stream = _process.StandardInput.BaseStream;
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SendFrame failed — bridge probably exited");
            try { Failed?.Invoke(this, ex.Message); } catch { }
        }
    }

    private void ReadStdoutLoop()
    {
        var reader = _process!.StandardOutput;
        try
        {
            while (!_process.HasExited)
            {
                var line = reader.ReadLine();
                if (line is null) break;
                if (line.Length == 0) continue;
                HandleJsonLine(line);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Python stdout reader aborted");
            try { Failed?.Invoke(this, ex.Message); } catch { }
        }
    }

    private void ReadStderrLoop()
    {
        var reader = _process!.StandardError;
        try
        {
            while (!_process.HasExited)
            {
                var line = reader.ReadLine();
                if (line is null) break;
                if (line.Length == 0) continue;
                _logger.LogInformation("[owwbridge-stderr] {Line}", line);
            }
        }
        catch { }
    }

    private void HandleJsonLine(string line)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(line);
        }
        catch
        {
            _logger.LogDebug("Dropping non-JSON line from bridge: {Line}", line);
            return;
        }

        if (node is not JsonObject obj) return;
        var evt = obj["event"]?.GetValue<string>();
        switch (evt)
        {
            case "ready":
                _readyEvent.Set();
                try { Ready?.Invoke(this, EventArgs.Empty); } catch { }
                break;

            case "wake":
                var keyword = obj["keyword"]?.GetValue<string>() ?? string.Empty;
                var confidence = obj["confidence"]?.GetValue<double>() ?? 0.0;
                var detection = new WakeWordDetection { Keyword = keyword, Confidence = confidence };
                try { Detected?.Invoke(this, detection); } catch { }
                break;

            case "error":
                var message = obj["message"]?.GetValue<string>() ?? "unknown error";
                _logger.LogWarning("Python bridge reported error: {Message}", message);
                try { Failed?.Invoke(this, message); } catch { }
                break;
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return default;
        var process = _process;
        _process = null;
        if (process is null) return default;

        try
        {
            // Closing stdin signals the Python side to exit cleanly.
            process.StandardInput.Close();
        }
        catch { }

        try
        {
            if (!process.WaitForExit(1500))
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch { }

        process.Dispose();
        _readyEvent.Dispose();
        return default;
    }
}
