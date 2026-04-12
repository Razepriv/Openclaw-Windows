namespace OpenClaw.Core.Voice;

/// <summary>
/// Pure state machine for a single voice session. Has no dependencies on
/// audio hardware, gateway clients, or UI — it accepts opaque inputs and
/// emits opaque outputs, which the <see cref="VoiceWakeCoordinator"/> turns
/// into real side effects.
///
/// The state transitions mirror the macOS <c>VoiceWakeRuntime</c> life cycle:
/// Idle → Listening → Triggered → Capturing → Final → Sending → Dismissed → Idle.
///
/// Driving the machine:
/// <list type="bullet">
///   <item><see cref="OnStart"/> — enter Listening (from Idle)</item>
///   <item><see cref="OnWakeDetected"/> — enter Triggered</item>
///   <item><see cref="OnPushToTalkStart"/> — enter Triggered from Listening or Idle</item>
///   <item><see cref="OnPartialTranscript"/> — stay in Capturing, update latest partial</item>
///   <item><see cref="OnFinalTranscript"/> — enter Final, then Sending, then Dismissed</item>
///   <item><see cref="OnSilenceTimeout"/> — collapse Capturing → Final(empty) → Dismissed</item>
///   <item><see cref="OnCancel"/> — any state → Dismissed, then Idle</item>
///   <item><see cref="OnStop"/> — any state → Idle (full teardown)</item>
/// </list>
/// </summary>
public sealed class VoiceWakeSession
{
    private readonly object _gate = new();
    private VoiceWakeSessionState _state = VoiceWakeSessionState.Idle;
    private VoiceSource? _activeSource;
    private string _partialTranscript = string.Empty;
    private string? _finalTranscript;

    public VoiceWakeSessionState State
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

    /// <summary>
    /// Fires whenever the machine transitions between states. Subscribers must
    /// not block — the machine holds its lock during the dispatch.
    /// </summary>
    public event EventHandler<VoiceWakeSessionEvent>? Event;

    /// <summary>Start listening for the wake word.</summary>
    public void OnStart()
    {
        Transition(VoiceWakeSessionState.Listening, VoiceWakeSessionEventKind.ListeningStarted);
    }

    /// <summary>Wake word matched. Moves to Triggered.</summary>
    public void OnWakeDetected(string keyword)
    {
        lock (_gate)
        {
            if (_state != VoiceWakeSessionState.Listening) return;
            _activeSource = VoiceSource.WakeWord;
            _state = VoiceWakeSessionState.Triggered;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
        }
        Raise(new VoiceWakeSessionEvent(VoiceWakeSessionEventKind.WakeTriggered, keyword));
        Transition(VoiceWakeSessionState.Capturing, VoiceWakeSessionEventKind.CaptureStarted);
    }

    /// <summary>User held the push-to-talk hotkey. Moves to Capturing with the PTT source.</summary>
    public void OnPushToTalkStart()
    {
        lock (_gate)
        {
            if (_state is VoiceWakeSessionState.Capturing or VoiceWakeSessionState.Final) return;
            _activeSource = VoiceSource.PushToTalk;
            _state = VoiceWakeSessionState.Triggered;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
        }
        Raise(new VoiceWakeSessionEvent(VoiceWakeSessionEventKind.PushToTalkStarted, null));
        Transition(VoiceWakeSessionState.Capturing, VoiceWakeSessionEventKind.CaptureStarted);
    }

    /// <summary>User released the push-to-talk hotkey. Finalize with whatever we've got.</summary>
    public void OnPushToTalkEnd()
    {
        lock (_gate)
        {
            if (_activeSource != VoiceSource.PushToTalk || _state != VoiceWakeSessionState.Capturing) return;
        }
        OnFinalTranscript(_partialTranscript);
    }

    /// <summary>Partial transcript update while capturing.</summary>
    public void OnPartialTranscript(string text)
    {
        lock (_gate)
        {
            if (_state != VoiceWakeSessionState.Capturing) return;
            _partialTranscript = text ?? string.Empty;
        }
        Raise(new VoiceWakeSessionEvent(VoiceWakeSessionEventKind.PartialTranscript, text));
    }

    /// <summary>Final transcript. Moves to Final → Sending → Dismissed → Idle.</summary>
    public void OnFinalTranscript(string text)
    {
        string trimmed = (text ?? string.Empty).Trim();

        lock (_gate)
        {
            if (_state != VoiceWakeSessionState.Capturing) return;
            _finalTranscript = trimmed;
            _state = VoiceWakeSessionState.Final;
        }
        Raise(new VoiceWakeSessionEvent(VoiceWakeSessionEventKind.FinalTranscript, trimmed));

        if (string.IsNullOrWhiteSpace(trimmed))
        {
            Dismiss(VoiceWakeSessionEventKind.Empty);
            return;
        }

        Transition(VoiceWakeSessionState.Sending, VoiceWakeSessionEventKind.SendRequested, payload: trimmed);
    }

    /// <summary>Gateway acknowledged the send. Dismiss the session.</summary>
    public void OnSendAcknowledged()
    {
        lock (_gate)
        {
            if (_state != VoiceWakeSessionState.Sending) return;
        }
        Dismiss(VoiceWakeSessionEventKind.SendAcknowledged);
    }

    /// <summary>Gateway rejected the send. Dismiss with an error.</summary>
    public void OnSendFailed(string error)
    {
        lock (_gate)
        {
            if (_state != VoiceWakeSessionState.Sending) return;
        }
        Raise(new VoiceWakeSessionEvent(VoiceWakeSessionEventKind.SendFailed, error));
        Dismiss(VoiceWakeSessionEventKind.Dismissed);
    }

    /// <summary>Silence exceeded the silence window. Collapse to empty/final.</summary>
    public void OnSilenceTimeout()
    {
        string snapshot;
        lock (_gate)
        {
            if (_state != VoiceWakeSessionState.Capturing) return;
            snapshot = _partialTranscript;
        }
        OnFinalTranscript(snapshot);
    }

    /// <summary>Abort the session. Moves to Idle.</summary>
    public void OnCancel()
    {
        lock (_gate)
        {
            if (_state == VoiceWakeSessionState.Idle) return;
        }
        Dismiss(VoiceWakeSessionEventKind.Cancelled);
    }

    /// <summary>Full stop — sets Idle without a dismiss event if already idle.</summary>
    public void OnStop()
    {
        VoiceWakeSessionState previous;
        lock (_gate)
        {
            previous = _state;
            _state = VoiceWakeSessionState.Idle;
            _activeSource = null;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
        }
        if (previous != VoiceWakeSessionState.Idle)
        {
            Raise(new VoiceWakeSessionEvent(VoiceWakeSessionEventKind.ListeningStopped, null));
        }
    }

    private void Dismiss(VoiceWakeSessionEventKind reason)
    {
        lock (_gate)
        {
            _state = VoiceWakeSessionState.Dismissed;
            _activeSource = null;
        }
        Raise(new VoiceWakeSessionEvent(reason, null));
        lock (_gate)
        {
            _state = VoiceWakeSessionState.Idle;
            _partialTranscript = string.Empty;
            _finalTranscript = null;
        }
        Raise(new VoiceWakeSessionEvent(VoiceWakeSessionEventKind.ReturnedToIdle, null));
    }

    private void Transition(VoiceWakeSessionState newState, VoiceWakeSessionEventKind kind, object? payload = null)
    {
        lock (_gate)
        {
            _state = newState;
        }
        Raise(new VoiceWakeSessionEvent(kind, payload));
    }

    private void Raise(VoiceWakeSessionEvent evt)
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

public enum VoiceWakeSessionState
{
    Idle,
    Listening,
    Triggered,
    Capturing,
    Final,
    Sending,
    Dismissed,
}

public sealed class VoiceWakeSessionEvent
{
    public VoiceWakeSessionEvent(VoiceWakeSessionEventKind kind, object? payload)
    {
        Kind = kind;
        Payload = payload;
    }

    public VoiceWakeSessionEventKind Kind { get; }
    public object? Payload { get; }
    public string? Text => Payload as string;
}

public enum VoiceWakeSessionEventKind
{
    ListeningStarted,
    ListeningStopped,
    WakeTriggered,
    PushToTalkStarted,
    CaptureStarted,
    PartialTranscript,
    FinalTranscript,
    Empty,
    SendRequested,
    SendAcknowledged,
    SendFailed,
    Cancelled,
    Dismissed,
    ReturnedToIdle,
}
