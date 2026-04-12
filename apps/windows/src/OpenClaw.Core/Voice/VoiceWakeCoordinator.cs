using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Core.Voice;

/// <summary>
/// Orchestrates a single end-to-end voice pipeline: mic → wake engine → (on
/// trigger) speech recognizer → agent client → dismiss. Ported from the macOS
/// <c>VoiceSessionCoordinator</c> + <c>VoiceWakeRuntime</c> pair.
///
/// The coordinator is deliberately split from the raw <see cref="VoiceWakeSession"/>
/// state machine so the state machine stays pure and easy to unit test without
/// touching audio or gateway mocks.
/// </summary>
public sealed class VoiceWakeCoordinator : IAsyncDisposable
{
    private readonly IWakeWordEngine _wakeWord;
    private readonly IMicCapture _mic;
    private readonly ISpeechRecognizer _recognizer;
    private readonly IAgentSender _agent;
    private readonly VoiceWakeConfig _config;
    private readonly ILogger<VoiceWakeCoordinator> _logger;
    private readonly VoiceWakeSession _session = new();

    private CancellationTokenSource? _runCts;
    private Task? _pipelineTask;
    private int _disposed;

    public event EventHandler<VoiceWakeSessionEvent>? SessionEvent
    {
        add { _session.Event += value; }
        remove { _session.Event -= value; }
    }

    public VoiceWakeSession Session => _session;

    public VoiceWakeCoordinator(
        IWakeWordEngine wakeWord,
        IMicCapture mic,
        ISpeechRecognizer recognizer,
        IAgentSender agent,
        VoiceWakeConfig config,
        ILogger<VoiceWakeCoordinator>? logger = null)
    {
        _wakeWord = wakeWord ?? throw new ArgumentNullException(nameof(wakeWord));
        _mic = mic ?? throw new ArgumentNullException(nameof(mic));
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _agent = agent ?? throw new ArgumentNullException(nameof(agent));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _logger = logger ?? NullLogger<VoiceWakeCoordinator>.Instance;
    }

    /// <summary>
    /// Start the pipeline. Safe to call once per instance.
    /// </summary>
    public Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_pipelineTask is not null)
        {
            return Task.CompletedTask;
        }
        _runCts = new CancellationTokenSource();
        _session.OnStart();
        _pipelineTask = Task.Run(() => RunPipelineAsync(_runCts.Token));
        return Task.CompletedTask;
    }

    /// <summary>Stop the pipeline. Safe to call multiple times.</summary>
    public async Task StopAsync()
    {
        var cts = _runCts;
        _runCts = null;
        if (cts is not null)
        {
            try { cts.Cancel(); } catch { }
        }

        var task = _pipelineTask;
        _pipelineTask = null;
        if (task is not null)
        {
            try { await task.ConfigureAwait(false); } catch { }
        }
        cts?.Dispose();
        _session.OnStop();
    }

    /// <summary>Manually trigger the push-to-talk pathway (call from hotkey handler).</summary>
    public void BeginPushToTalk() => _session.OnPushToTalkStart();

    /// <summary>End push-to-talk (call from hotkey release).</summary>
    public void EndPushToTalk() => _session.OnPushToTalkEnd();

    private async Task RunPipelineAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var frame in _mic.ReadFramesAsync(cancellationToken).ConfigureAwait(false))
            {
                if (cancellationToken.IsCancellationRequested) break;

                // Wake-word stage is only armed while Listening. During Capturing we
                // stop feeding the wake engine so it cannot double-trigger.
                if (_session.State == VoiceWakeSessionState.Listening)
                {
                    int idx = SafeProcessFrame(frame);
                    if (idx >= 0 && idx < _wakeWord.Keywords.Count)
                    {
                        var keyword = _wakeWord.Keywords[idx];
                        _logger.LogInformation("Wake word detected: {Keyword}", keyword);
                        _session.OnWakeDetected(keyword);
                        _ = Task.Run(() => RunCaptureAsync(cancellationToken));
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Voice pipeline aborted");
        }
    }

    private int SafeProcessFrame(short[] frame)
    {
        try
        {
            return _wakeWord.ProcessFrame(frame);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Wake engine ProcessFrame threw");
            return -1;
        }
    }

    private async Task RunCaptureAsync(CancellationToken cancellationToken)
    {
        using var captureCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        captureCts.CancelAfter(TimeSpan.FromSeconds(_config.CaptureHardStopSeconds));

        try
        {
            var lastActivity = DateTimeOffset.UtcNow;
            string? lastText = null;

            await foreach (var evt in _recognizer
                               .RecognizeAsync(_config.Locale, captureCts.Token)
                               .ConfigureAwait(false))
            {
                lastActivity = DateTimeOffset.UtcNow;
                if (evt.IsFinal)
                {
                    _session.OnFinalTranscript(evt.Text);
                    lastText = evt.Text;
                    break;
                }
                _session.OnPartialTranscript(evt.Text);
                lastText = evt.Text;

                var silenceBudget = TimeSpan.FromSeconds(_config.SilenceWindowSeconds);
                if (DateTimeOffset.UtcNow - lastActivity > silenceBudget)
                {
                    _session.OnSilenceTimeout();
                    break;
                }
            }

            if (_session.State == VoiceWakeSessionState.Sending &&
                !string.IsNullOrWhiteSpace(_session.FinalTranscript))
            {
                await ForwardAsync(_session.FinalTranscript!, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { /* normal */ }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Capture session failed");
            _session.OnCancel();
        }
    }

    private async Task ForwardAsync(string transcript, CancellationToken cancellationToken)
    {
        var invocation = new AgentInvocation
        {
            Message = transcript,
            Channel = "webchat",
            Thinking = "low",
            SessionKey = "main",
        };
        var result = await _agent.SendAsync(invocation, cancellationToken).ConfigureAwait(false);
        if (result.Ok)
        {
            _session.OnSendAcknowledged();
        }
        else
        {
            _session.OnSendFailed(result.ErrorMessage ?? "agent send failed");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await StopAsync().ConfigureAwait(false);
        await _recognizer.DisposeAsync().ConfigureAwait(false);
        await _mic.DisposeAsync().ConfigureAwait(false);
        try { _wakeWord.Dispose(); } catch { }
    }
}
