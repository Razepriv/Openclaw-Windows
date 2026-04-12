using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Voice;

namespace OpenClaw.Node.Voice;

/// <summary>
/// <see cref="IWakeWordEngine"/> implementation that delegates to an
/// <see cref="IWakeWordBridge"/> (defaults to a Python subprocess running
/// <c>openwakeword</c>). The Phase 2 mic capture emits 1280-sample frames
/// natively; this engine also buffers internally so callers that pass smaller
/// frames (for example a future resampling pipeline) still work correctly.
///
/// The engine is intentionally detached from Phase 3's <c>TalkModeSession</c>
/// — the wake-word layer and the Talk Mode conversation layer share nothing
/// beyond the mic pipeline, so swapping wake engines is a pure internal
/// change.
///
/// Built-in OpenWakeWord keyword map (matches the <c>openwakeword</c>
/// package's default model set):
/// <list type="bullet">
///   <item><c>jarvis</c> → <c>hey_jarvis</c></item>
///   <item><c>alexa</c> → <c>alexa</c></item>
///   <item><c>mycroft</c> → <c>hey_mycroft</c></item>
///   <item><c>rhasspy</c> → <c>hey_rhasspy</c></item>
/// </list>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OpenWakeWordEngine : IWakeWordEngine
{
    /// <summary>OpenWakeWord requires exactly 1280 samples per frame (80 ms @ 16 kHz).</summary>
    public const int FrameSamples = 1280;

    /// <summary>
    /// Human-facing wake-word name → openwakeword model name. Users pick a
    /// friendly name in Settings; the bridge script translates it to the
    /// underlying model.
    /// </summary>
    public static IReadOnlyDictionary<string, string> BuiltInKeywordMap { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "jarvis", "hey_jarvis" },
            { "alexa", "alexa" },
            { "mycroft", "hey_mycroft" },
            { "rhasspy", "hey_rhasspy" },
        };

    public static IEnumerable<string> SupportedBuiltInKeywords => BuiltInKeywordMap.Keys;

    private readonly IWakeWordBridge _bridge;
    private readonly string[] _keywords;
    private readonly ILogger<OpenWakeWordEngine> _logger;

    // Lock-free single-producer single-consumer buffer for re-framing.
    private readonly List<short> _buffer = new(FrameSamples * 2);

    // Latest detection index, read by ProcessFrame from any thread.
    private int _pendingIndex = -1;
    private int _disposed;

    /// <summary>
    /// Construct an engine from a pre-built bridge. Tests pass a fake bridge;
    /// production uses <see cref="PythonWakeWordBridge"/>.
    /// </summary>
    public OpenWakeWordEngine(
        IWakeWordBridge bridge,
        IReadOnlyList<string> keywords,
        ILogger<OpenWakeWordEngine>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        ArgumentNullException.ThrowIfNull(keywords);
        if (keywords.Count == 0)
        {
            throw new ArgumentException("at least one keyword required", nameof(keywords));
        }

        _bridge = bridge;
        _keywords = keywords.ToArray();
        _logger = logger ?? NullLogger<OpenWakeWordEngine>.Instance;

        bridge.Detected += OnBridgeDetected;
    }

    /// <summary>
    /// Convenience factory for production: validates keyword names, launches
    /// the Python subprocess, and returns a ready engine.
    /// </summary>
    public static OpenWakeWordEngine Create(
        string pythonPath,
        string scriptPath,
        IReadOnlyList<string> keywords,
        double threshold,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        if (keywords.Count == 0)
        {
            throw new ArgumentException("at least one keyword required", nameof(keywords));
        }

        var normalized = new List<string>(keywords.Count);
        foreach (var raw in keywords)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var trimmed = raw.Trim();
            if (!BuiltInKeywordMap.ContainsKey(trimmed))
            {
                throw new ArgumentException(
                    $"Unknown OpenWakeWord keyword '{trimmed}'. Supported: " +
                    string.Join(", ", SupportedBuiltInKeywords),
                    nameof(keywords));
            }
            normalized.Add(trimmed);
        }

        if (normalized.Count == 0)
        {
            throw new ArgumentException("no valid keywords after normalization", nameof(keywords));
        }

        var bridgeLogger = loggerFactory?.CreateLogger<PythonWakeWordBridge>();
        var engineLogger = loggerFactory?.CreateLogger<OpenWakeWordEngine>();

        var bridge = new PythonWakeWordBridge(pythonPath, scriptPath, normalized, threshold, bridgeLogger);
        bridge.Start();
        return new OpenWakeWordEngine(bridge, normalized, engineLogger);
    }

    public IReadOnlyList<string> Keywords => _keywords;

    /// <summary>
    /// Preferred frame size — the mic pipeline should emit frames of this size
    /// when possible. The engine still accepts smaller frames and re-frames
    /// internally, so using a different size is a performance hit, not a bug.
    /// </summary>
    public int FrameLength => FrameSamples;

    public int ProcessFrame(short[] pcm16)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(pcm16);

        // Re-frame: accumulate until we have FrameSamples, then forward.
        _buffer.AddRange(pcm16);
        while (_buffer.Count >= FrameSamples)
        {
            var frame = new short[FrameSamples];
            _buffer.CopyTo(0, frame, 0, FrameSamples);
            _buffer.RemoveRange(0, FrameSamples);
            try
            {
                _bridge.SendFrame(frame);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Bridge SendFrame threw");
            }
        }

        // Consume any detection the bridge has queued since the last call.
        var idx = Interlocked.Exchange(ref _pendingIndex, -1);
        return idx;
    }

    private void OnBridgeDetected(object? sender, WakeWordDetection e)
    {
        // Map the detected keyword name back to our registered index. OpenWakeWord
        // returns the OpenClaw-facing name because the Python script does the
        // mapping before emitting its JSON line, so ordinal equality works.
        for (int i = 0; i < _keywords.Length; i++)
        {
            if (string.Equals(_keywords[i], e.Keyword, StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Exchange(ref _pendingIndex, i);
                return;
            }
        }
        _logger.LogWarning("Bridge detected unknown keyword '{Keyword}'", e.Keyword);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _bridge.Detected -= OnBridgeDetected;
        try
        {
            _bridge.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        }
        catch { }
    }
}
