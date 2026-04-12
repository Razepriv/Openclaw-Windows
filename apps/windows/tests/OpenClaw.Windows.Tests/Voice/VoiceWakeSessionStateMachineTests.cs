using FluentAssertions;
using OpenClaw.Core.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class VoiceWakeSessionStateMachineTests
{
    [Fact]
    public void InitialState_IsIdle()
    {
        var session = new VoiceWakeSession();
        session.State.Should().Be(VoiceWakeSessionState.Idle);
        session.ActiveSource.Should().BeNull();
        session.PartialTranscript.Should().BeEmpty();
        session.FinalTranscript.Should().BeNull();
    }

    [Fact]
    public void OnStart_TransitionsToListening()
    {
        var session = new VoiceWakeSession();
        var events = CollectEvents(session);
        session.OnStart();

        session.State.Should().Be(VoiceWakeSessionState.Listening);
        events.Should().ContainSingle(e => e.Kind == VoiceWakeSessionEventKind.ListeningStarted);
    }

    [Fact]
    public void OnWakeDetected_FromListening_EntersCapturingViaTriggered()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        var events = CollectEvents(session);

        session.OnWakeDetected("jarvis");

        session.State.Should().Be(VoiceWakeSessionState.Capturing);
        session.ActiveSource.Should().Be(VoiceSource.WakeWord);
        events.Select(e => e.Kind).Should().ContainInOrder(
            VoiceWakeSessionEventKind.WakeTriggered,
            VoiceWakeSessionEventKind.CaptureStarted);
        events.First(e => e.Kind == VoiceWakeSessionEventKind.WakeTriggered).Text.Should().Be("jarvis");
    }

    [Fact]
    public void OnWakeDetected_WhenIdle_IsIgnored()
    {
        var session = new VoiceWakeSession();
        var events = CollectEvents(session);
        session.OnWakeDetected("jarvis");

        session.State.Should().Be(VoiceWakeSessionState.Idle);
        events.Should().BeEmpty();
    }

    [Fact]
    public void OnPartialTranscript_WhileCapturing_UpdatesLatest()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        var events = CollectEvents(session);

        session.OnPartialTranscript("hello");
        session.OnPartialTranscript("hello world");

        session.PartialTranscript.Should().Be("hello world");
        events.Count(e => e.Kind == VoiceWakeSessionEventKind.PartialTranscript).Should().Be(2);
    }

    [Fact]
    public void OnPartialTranscript_WhenListening_IsIgnored()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        var events = CollectEvents(session);

        session.OnPartialTranscript("hello");

        session.PartialTranscript.Should().BeEmpty();
        events.Should().NotContain(e => e.Kind == VoiceWakeSessionEventKind.PartialTranscript);
    }

    [Fact]
    public void OnFinalTranscript_NonEmpty_EntersSending()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        var events = CollectEvents(session);

        session.OnFinalTranscript("what time is it");

        session.State.Should().Be(VoiceWakeSessionState.Sending);
        session.FinalTranscript.Should().Be("what time is it");
        events.Select(e => e.Kind).Should().ContainInOrder(
            VoiceWakeSessionEventKind.FinalTranscript,
            VoiceWakeSessionEventKind.SendRequested);
    }

    [Fact]
    public void OnFinalTranscript_Empty_ShortCircuitsToDismissed()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        var events = CollectEvents(session);

        session.OnFinalTranscript("   ");

        session.State.Should().Be(VoiceWakeSessionState.Idle);
        events.Select(e => e.Kind).Should().Contain(VoiceWakeSessionEventKind.Empty);
        events.Select(e => e.Kind).Should().Contain(VoiceWakeSessionEventKind.ReturnedToIdle);
    }

    [Fact]
    public void OnSendAcknowledged_ReturnsToIdle()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello there");
        var events = CollectEvents(session);

        session.OnSendAcknowledged();

        session.State.Should().Be(VoiceWakeSessionState.Idle);
        events.Select(e => e.Kind).Should().ContainInOrder(
            VoiceWakeSessionEventKind.SendAcknowledged,
            VoiceWakeSessionEventKind.ReturnedToIdle);
    }

    [Fact]
    public void OnSendFailed_ReturnsToIdle_AndEmitsFailedEvent()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello there");
        var events = CollectEvents(session);

        session.OnSendFailed("network down");

        session.State.Should().Be(VoiceWakeSessionState.Idle);
        events.Should().Contain(e => e.Kind == VoiceWakeSessionEventKind.SendFailed && e.Text == "network down");
    }

    [Fact]
    public void OnSilenceTimeout_FinalizesWithPartialText()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnPartialTranscript("halfway there");

        session.OnSilenceTimeout();

        session.FinalTranscript.Should().Be("halfway there");
        session.State.Should().Be(VoiceWakeSessionState.Sending);
    }

    [Fact]
    public void OnCancel_AnyState_ReturnsToIdle()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnPartialTranscript("in progress");
        var events = CollectEvents(session);

        session.OnCancel();

        session.State.Should().Be(VoiceWakeSessionState.Idle);
        events.Should().Contain(e => e.Kind == VoiceWakeSessionEventKind.Cancelled);
        events.Should().Contain(e => e.Kind == VoiceWakeSessionEventKind.ReturnedToIdle);
    }

    [Fact]
    public void OnStop_AnyState_ForcesIdle()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        var events = CollectEvents(session);

        session.OnStop();

        session.State.Should().Be(VoiceWakeSessionState.Idle);
        session.ActiveSource.Should().BeNull();
        events.Should().Contain(e => e.Kind == VoiceWakeSessionEventKind.ListeningStopped);
    }

    [Fact]
    public void OnPushToTalkStart_TransitionsToCapturing_WithPttSource()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        var events = CollectEvents(session);

        session.OnPushToTalkStart();

        session.State.Should().Be(VoiceWakeSessionState.Capturing);
        session.ActiveSource.Should().Be(VoiceSource.PushToTalk);
        events.Select(e => e.Kind).Should().ContainInOrder(
            VoiceWakeSessionEventKind.PushToTalkStarted,
            VoiceWakeSessionEventKind.CaptureStarted);
    }

    [Fact]
    public void OnPushToTalkEnd_FinalizesCurrentPartialText()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnPushToTalkStart();
        session.OnPartialTranscript("hold to talk message");

        session.OnPushToTalkEnd();

        session.FinalTranscript.Should().Be("hold to talk message");
        session.State.Should().Be(VoiceWakeSessionState.Sending);
    }

    [Fact]
    public void MultipleWakeTriggers_SecondIsIgnoredWhileCapturing()
    {
        var session = new VoiceWakeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnPartialTranscript("first utterance");

        session.OnWakeDetected("jarvis");

        // Still in Capturing from the first trigger — partial preserved
        session.State.Should().Be(VoiceWakeSessionState.Capturing);
        session.PartialTranscript.Should().Be("first utterance");
    }

    private static List<VoiceWakeSessionEvent> CollectEvents(VoiceWakeSession session)
    {
        var events = new List<VoiceWakeSessionEvent>();
        session.Event += (_, e) => events.Add(e);
        return events;
    }
}
