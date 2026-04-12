using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Core.Voice;

/// <summary>
/// Orchestrates a full multi-turn Talk Mode conversation:
/// mic → wake engine → speech recognizer → <c>chat.send</c> → <c>chat</c>
/// event stream → <c>talk.speak</c> → audio playback → repeat.
///
/// Sits on top of the same Phase 2 mic pipeline used by
/// <see cref="VoiceWakeCoordinator"/> but is a distinct orchestrator — the
/// two never run at the same time. Which one activates depends on whether
/// <see cref="VoiceWakeConfig.TriggersTalkMode"/> is set in the user config.
///
/// The controller is deliberately kept free of any Windows/WPF dependencies
/// so it can be unit-tested with purely mock <see cref="IWakeWordEngine"/>,
/// <see cref="IMicCapture"/>, <see cref="ISpeechRecognizer"/>,
/// <see cref="IChatSender"/>, <see cref="IChatEventStream"/>,
/// <see cref="ITalkSpeaker"/>, and <see cref="ITtsPlayer"/>.
/// </summary>
public sealed class TalkModeController : IAsyncDisposable
{
    private readonly IWakeWordEngine _wakeWord;
    private readonly IMicCapture _mic;
    private readonly ISpeechRecognizer _recognizer;
    private readonly IChatSender _chatSender;
    private readonly IChatEventStream _chatEvents;
    private readonly ITalkSpeaker _talkSpeaker;
    private readonly ITtsPlayer _ttsPlayer;
    private readonly TalkModeConfig _config;
    private readonly VoiceWakeConfig _voiceConfig;
    private readonly ILogger<TalkModeController> _logger;
    private readonly BargeInDetector _bargeIn;
    private readonly TalkModeSession _session;

    private CancellationTokenSource? _runCts;
    private CancellationTokenSource? _playbackCts;
    private Task? _pipelineTask;
    private int _disposed;

    public TalkModeController(
        IWakeWordEngine wakeWord,
        IMicCapture mic,
        ISpeechRecognizer recognizer,
        IChatSender chatSender,
        IChatEventStream chatEvents,
        ITalkSpeaker talkSpeaker,
        ITtsPlayer ttsPlayer,
        TalkModeConfig talkConfig,
        VoiceWakeConfig voiceConfig,
        ILogger<TalkModeController>? logger = null)
    {
        _wakeWord = wakeWord ?? throw new ArgumentNullException(nameof(wakeWord));
        _mic = mic ?? throw new ArgumentNullException(nameof(mic));
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _chatSender = chatSender ?? throw new ArgumentNullException(nameof(chatSender));
        _chatEvents = chatEvents ?? throw new ArgumentNullException(nameof(chatEvents));
        _talkSpeaker = talkSpeaker ?? throw new ArgumentNullException(nameof(talkSpeaker));
        _ttsPlayer = ttsPlayer ?? throw new ArgumentNullException(nameof(ttsPlayer));
        _config = talkConfig ?? throw new ArgumentNullException(nameof(talkConfig));
        _voiceConfig = voiceConfig ?? throw new ArgumentNullException(nameof(voiceConfig));
        _logger = logger ?? NullLogger<TalkModeController>.Instance;

        _session = new TalkModeSession
        {
            ContinueAfterReply = _config.ContinueAfterReply,
            MaxTurnsPerSession = _config.MaxTurnsPerSession,
        };
        _bargeIn = new BargeInDetector(
            _config.BargeInRmsThreshold,
            TimeSpan.FromMilliseconds(_config.BargeInSustainMs));
        _bargeIn.BargeInFired += (_, _) => _session.OnBargeIn();
    }

    /// <summary>Underlying state machine — exposed for tests and UI.</summary>
    public TalkModeSession Session => _session;

    /// <summary>Subscribe to live state-machine events.</summary>
    public event EventHandler<TalkModeSessionEvent>? SessionEvent
    {
        add { _session.Event += value; }
        remove { _session.Event -= value; }
    }

    public Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_pipelineTask is not null) return Task.CompletedTask;
        _runCts = new CancellationTokenSource();
        _session.OnStart();
        _pipelineTask = Task.Run(() => RunPipelineAsync(_runCts.Token));
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        try { _playbackCts?.Cancel(); } catch { }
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

    public void BeginPushToTalk() => _session.OnPushToTalkStart();
    public void EndPushToTalk() => _session.OnPushToTalkEnd();

    private async Task RunPipelineAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var frame in _mic.ReadFramesAsync(cancellationToken).ConfigureAwait(false))
            {
                if (cancellationToken.IsCancellationRequested) break;

                var state = _session.State;

                // Feed the barge-in detector during playback.
                if (state == TalkModeSessionState.Speaking)
                {
                    double rms = ComputeRms(frame);
                    _bargeIn.Feed(rms, DateTimeOffset.UtcNow);
                }

                // Wake-word engine is only armed while Listening.
                if (state == TalkModeSessionState.Listening)
                {
                    int idx = SafeProcessFrame(frame);
                    if (idx >= 0 && idx < _wakeWord.Keywords.Count)
                    {
                        var keyword = _wakeWord.Keywords[idx];
                        _logger.LogInformation("Talk Mode wake word detected: {Keyword}", keyword);
                        _session.OnWakeDetected(keyword);
                        _ = Task.Run(() => RunTurnAsync(cancellationToken), cancellationToken);
                    }
                }
            }
        }
        catch (OperationCanceledException) { /* normal */ }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Talk Mode pipeline aborted");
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

    private static double ComputeRms(short[] pcm16)
    {
        if (pcm16.Length == 0) return 0.0;
        double sumSquares = 0.0;
        for (int i = 0; i < pcm16.Length; i++)
        {
            double normalized = pcm16[i] / 32768.0;
            sumSquares += normalized * normalized;
        }
        return Math.Sqrt(sumSquares / pcm16.Length);
    }

    /// <summary>
    /// Runs a single turn end-to-end: capture → chat.send → chat event stream
    /// → talk.speak → playback. On completion, the session transitions back
    /// to Listening (multi-turn) or Dismissing (single-turn or budget hit).
    /// </summary>
    private async Task RunTurnAsync(CancellationToken cancellationToken)
    {
        try
        {
            // 1. Capture the user's utterance using the same pattern as Phase 2.
            var transcript = await CaptureUtteranceAsync(cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(transcript))
            {
                return;
            }

            // 2. Forward via chat.send.
            var idempotencyKey = Guid.NewGuid().ToString("D");
            var sendResult = await _chatSender.SendAsync(new ChatSendRequest
            {
                Message = transcript,
                Thinking = "low",
                SessionKey = "main",
                IdempotencyKey = idempotencyKey,
            }, cancellationToken).ConfigureAwait(false);

            if (!sendResult.Ok || string.IsNullOrEmpty(sendResult.RunId))
            {
                var msg = sendResult.ErrorMessage ?? "chat.send returned no runId";
                _session.OnChatError(msg);
                return;
            }

            // 3. Subscribe to chat events for this run and collect the reply.
            string? assistantText = await AwaitAssistantReplyAsync(sendResult.RunId!, cancellationToken)
                .ConfigureAwait(false);
            if (assistantText is null) return;

            // 4. Synthesize TTS via talk.speak.
            var speakResult = await _talkSpeaker.SpeakAsync(new TalkSpeakRequest
            {
                Text = assistantText,
                VoiceId = _config.VoiceId,
                ModelId = _config.ModelId,
                Language = _config.Language,
                Speed = _config.Speed,
            }, cancellationToken).ConfigureAwait(false);

            if (!speakResult.Ok || speakResult.AudioBytes is null)
            {
                var msg = speakResult.ErrorMessage ?? "talk.speak failed";
                _logger.LogWarning("Talk Mode TTS failed: {Error}", msg);
                _session.OnChatError(msg);
                return;
            }

            // 5. Play the audio. Barge-in can cancel mid-stream.
            _bargeIn.Start();
            using var playbackCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _playbackCts = playbackCts;
            try
            {
                await _ttsPlayer.PlayAsync(speakResult.AudioBytes, speakResult.MimeType, playbackCts.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) { /* barge-in or stop */ }
            finally
            {
                _playbackCts = null;
                _bargeIn.Reset();
            }

            // If the session is still in Speaking state (no barge-in fired), complete naturally.
            if (_session.State == TalkModeSessionState.Speaking)
            {
                _session.OnPlaybackCompleted();
            }

            // If multi-turn, the RunPipelineAsync loop is already back on the wake path.
            // Start a follow-up turn immediately without waiting for another wake word.
            if (_session.State == TalkModeSessionState.Listening && _config.ContinueAfterReply)
            {
                _session.OnWakeDetected("(follow-up)");
                _ = Task.Run(() => RunTurnAsync(cancellationToken), cancellationToken);
            }
        }
        catch (OperationCanceledException) { /* pipeline teardown */ }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Talk Mode turn failed");
            _session.OnChatError(ex.Message);
        }
    }

    private async Task<string?> CaptureUtteranceAsync(CancellationToken cancellationToken)
    {
        using var captureCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        captureCts.CancelAfter(TimeSpan.FromSeconds(_voiceConfig.CaptureHardStopSeconds));

        try
        {
            await foreach (var evt in _recognizer
                               .RecognizeAsync(_voiceConfig.Locale, captureCts.Token)
                               .ConfigureAwait(false))
            {
                if (evt.IsFinal)
                {
                    _session.OnFinalTranscript(evt.Text);
                    return _session.FinalTranscript;
                }
                _session.OnPartialTranscript(evt.Text);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Capture failed");
        }
        return _session.FinalTranscript;
    }

    private async Task<string?> AwaitAssistantReplyAsync(string runId, CancellationToken cancellationToken)
    {
        using var replyCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        replyCts.CancelAfter(TimeSpan.FromSeconds(_config.ReplyTimeoutSeconds));

        string? finalText = null;
        try
        {
            await foreach (var chatEvent in _chatEvents
                               .WaitForRunAsync(runId, replyCts.Token)
                               .ConfigureAwait(false))
            {
                switch (chatEvent.State)
                {
                    case ChatEventState.Delta:
                        var deltaText = chatEvent.ExtractText();
                        if (!string.IsNullOrEmpty(deltaText)) _session.OnChatDelta(deltaText);
                        break;

                    case ChatEventState.Final:
                        finalText = chatEvent.ExtractText();
                        _session.OnChatFinal(finalText);
                        return finalText;

                    case ChatEventState.Aborted:
                        _session.OnChatError(chatEvent.ErrorMessage ?? "run aborted");
                        return null;

                    case ChatEventState.Error:
                        _session.OnChatError(chatEvent.ErrorMessage ?? "run errored");
                        return null;
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            _session.OnChatError($"timed out after {_config.ReplyTimeoutSeconds}s waiting for reply");
        }
        catch (Exception ex)
        {
            _session.OnChatError(ex.Message);
        }
        return finalText;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await StopAsync().ConfigureAwait(false);
        await _ttsPlayer.DisposeAsync().ConfigureAwait(false);
        await _recognizer.DisposeAsync().ConfigureAwait(false);
        await _mic.DisposeAsync().ConfigureAwait(false);
        try { _wakeWord.Dispose(); } catch { }
    }
}
