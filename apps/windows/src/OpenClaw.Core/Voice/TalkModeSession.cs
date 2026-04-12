namespace OpenClaw.Core.Voice;

/// <summary>
/// Pure state machine for a multi-turn Talk Mode conversation. Has no
/// dependencies on audio hardware, the gateway, or UI — the
/// <see cref="Voice.TalkModeController"/> owns the real components and drives
/// this machine with opaque events.
///
/// Life cycle:
/// <code>
/// Idle
///   ↓ OnStart()
/// Listening
///   ↓ OnWakeDetected / OnPushToTalk
/// Capturing
///   ├─ OnPartialTranscript → stays in Capturing (updates latest partial)
///   ├─ OnFinalTranscript(empty) → Listening (if multi-turn) or Dismissing
///   └─ OnFinalTranscript(text) → Thinking
/// Thinking
///   ├─ OnChatDelta(text) → stays in Thinking (updates reply partial)
///   ├─ OnChatFinal(text) → Speaking
///   └─ OnChatError / OnChatTimeout → Dismissing
/// Speaking
///   ├─ OnBargeIn → Capturing
///   └─ OnPlaybackCompleted → Listening (multi-turn) or Dismissing (single-turn)
/// Dismissing
///   ↓ automatic
/// Idle
/// </code>
/// </summary>
public sealed class TalkModeSession
{
    private readonly object _gate = new();
    private TalkModeSessionState _state = TalkModeSessionState.Idle;
    private VoiceSource? _activeSource;
    private string _partialTranscript = string.Empty;
    private string? _finalTranscript;
    private string _partialReply = string.Empty;
    private string? _finalReply;
    private int _turnsElapsed;

    public bool ContinueAfterReply { get; set; } = true;
    public int MaxTurnsPerSession { get; set; } = 10;

    public TalkModeSessionState State
    {
        get { lock (_gate) return _state; }
    }

    public VoiceSource? ActiveSource
    {
        get { lock (_gate) return _activeSource; }
    }

    public string PartialTranscript
    {
        get { lock (_gate) return _partialTranscript; }
    }

    public string? FinalTranscript
    {
        get { lock (_gate) return _finalTranscript; }
    }

    public string PartialReply
    {
        get { lock (_gate) return _partialReply; }
    }

    public string? FinalReply
    {
        get { lock (_gate) return _finalReply; }
    }

    public int TurnsElapsed
    {
        get { lock (_gate) return _turnsElapsed; }
    }

    /// <summary>Fires on every state transition and opaque status update.</summary>
    public event EventHandler<TalkModeSessionEvent>? Event;

    public void OnStart()
    {
        Transition(TalkModeSessionState.Listening, TalkModeSessionEventKind.ListeningStarted);
    }

    public void OnWakeDetected(string keyword)
    {
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Listening) return;
            _activeSource = VoiceSource.WakeWord;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
            _partialReply = string.Empty;
            _finalReply = null;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.WakeTriggered, keyword));
        Transition(TalkModeSessionState.Capturing, TalkModeSessionEventKind.CaptureStarted);
    }

    public void OnPushToTalkStart()
    {
        lock (_gate)
        {
            if (_state is TalkModeSessionState.Capturing or TalkModeSessionState.Thinking or TalkModeSessionState.Speaking)
            {
                return;
            }
            _activeSource = VoiceSource.PushToTalk;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
            _partialReply = string.Empty;
            _finalReply = null;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.PushToTalkStarted, null));
        Transition(TalkModeSessionState.Capturing, TalkModeSessionEventKind.CaptureStarted);
    }

    public void OnPushToTalkEnd()
    {
        lock (_gate)
        {
            if (_activeSource != VoiceSource.PushToTalk || _state != TalkModeSessionState.Capturing) return;
        }
        OnFinalTranscript(_partialTranscript);
    }

    public void OnPartialTranscript(string text)
    {
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Capturing) return;
            _partialTranscript = text ?? string.Empty;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.PartialTranscript, text));
    }

    public void OnFinalTranscript(string text)
    {
        string trimmed = (text ?? string.Empty).Trim();
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Capturing) return;
            _finalTranscript = trimmed;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.FinalTranscript, trimmed));

        if (string.IsNullOrEmpty(trimmed))
        {
            // No user input — bounce back to Listening (if budget allows) or dismiss.
            if (CanContinue())
            {
                Transition(TalkModeSessionState.Listening, TalkModeSessionEventKind.ReturnedToListening);
            }
            else
            {
                Dismiss(TalkModeSessionEventKind.Empty);
            }
            return;
        }

        Transition(TalkModeSessionState.Thinking, TalkModeSessionEventKind.ThinkingStarted, payload: trimmed);
    }

    public void OnChatDelta(string partialReply)
    {
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Thinking) return;
            _partialReply = partialReply ?? string.Empty;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.ReplyDelta, partialReply));
    }

    public void OnChatFinal(string replyText)
    {
        string trimmed = (replyText ?? string.Empty).Trim();
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Thinking) return;
            _finalReply = trimmed;
            _turnsElapsed++;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.ReplyFinal, trimmed));

        if (string.IsNullOrEmpty(trimmed))
        {
            // No assistant text to speak — fall back to listening or dismiss.
            if (CanContinue())
            {
                Transition(TalkModeSessionState.Listening, TalkModeSessionEventKind.ReturnedToListening);
            }
            else
            {
                Dismiss(TalkModeSessionEventKind.Dismissed);
            }
            return;
        }

        Transition(TalkModeSessionState.Speaking, TalkModeSessionEventKind.SpeakingStarted, payload: trimmed);
    }

    public void OnChatError(string errorMessage)
    {
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Thinking) return;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.Error, errorMessage));
        Dismiss(TalkModeSessionEventKind.Dismissed);
    }

    public void OnPlaybackCompleted()
    {
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Speaking) return;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.PlaybackCompleted, null));

        if (CanContinue())
        {
            Transition(TalkModeSessionState.Listening, TalkModeSessionEventKind.ReturnedToListening);
        }
        else
        {
            Dismiss(TalkModeSessionEventKind.ConversationEnded);
        }
    }

    public void OnBargeIn()
    {
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Speaking) return;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
            _partialReply = string.Empty;
            _finalReply = null;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.BargeInTriggered, null));
        Transition(TalkModeSessionState.Capturing, TalkModeSessionEventKind.CaptureStarted);
    }

    public void OnInterTurnSilenceTimeout()
    {
        lock (_gate)
        {
            if (_state != TalkModeSessionState.Listening) return;
        }
        Dismiss(TalkModeSessionEventKind.ConversationEnded);
    }

    public void OnCancel()
    {
        lock (_gate)
        {
            if (_state == TalkModeSessionState.Idle) return;
        }
        Dismiss(TalkModeSessionEventKind.Cancelled);
    }

    public void OnStop()
    {
        TalkModeSessionState previous;
        lock (_gate)
        {
            previous = _state;
            _state = TalkModeSessionState.Idle;
            _activeSource = null;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
            _partialReply = string.Empty;
            _finalReply = null;
            _turnsElapsed = 0;
        }
        if (previous != TalkModeSessionState.Idle)
        {
            Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.ListeningStopped, null));
        }
    }

    private bool CanContinue()
    {
        lock (_gate)
        {
            return ContinueAfterReply && _turnsElapsed < MaxTurnsPerSession;
        }
    }

    private void Dismiss(TalkModeSessionEventKind reason)
    {
        lock (_gate)
        {
            _state = TalkModeSessionState.Dismissing;
            _activeSource = null;
        }
        Raise(new TalkModeSessionEvent(reason, null));
        lock (_gate)
        {
            _state = TalkModeSessionState.Idle;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
            _partialReply = string.Empty;
            _finalReply = null;
            _turnsElapsed = 0;
        }
        Raise(new TalkModeSessionEvent(TalkModeSessionEventKind.ReturnedToIdle, null));
    }

    private void Transition(
        TalkModeSessionState newState,
        TalkModeSessionEventKind kind,
        object? payload = null)
    {
        lock (_gate)
        {
            _state = newState;
        }
        Raise(new TalkModeSessionEvent(kind, payload));
    }

    private void Raise(TalkModeSessionEvent evt)
    {
        try
        {
            Event?.Invoke(this, evt);
        }
        catch
        {
            // Observers must not break the state machine.
        }
    }
}

public enum TalkModeSessionState
{
    Idle,
    Listening,
    Capturing,
    Thinking,
    Speaking,
    Dismissing,
}

public sealed class TalkModeSessionEvent
{
    public TalkModeSessionEvent(TalkModeSessionEventKind kind, object? payload)
    {
        Kind = kind;
        Payload = payload;
    }

    public TalkModeSessionEventKind Kind { get; }
    public object? Payload { get; }
    public string? Text => Payload as string;
}

public enum TalkModeSessionEventKind
{
    ListeningStarted,
    ListeningStopped,
    WakeTriggered,
    PushToTalkStarted,
    CaptureStarted,
    PartialTranscript,
    FinalTranscript,
    ThinkingStarted,
    ReplyDelta,
    ReplyFinal,
    SpeakingStarted,
    PlaybackCompleted,
    BargeInTriggered,
    ReturnedToListening,
    Empty,
    Cancelled,
    ConversationEnded,
    Dismissed,
    Error,
    ReturnedToIdle,
}
