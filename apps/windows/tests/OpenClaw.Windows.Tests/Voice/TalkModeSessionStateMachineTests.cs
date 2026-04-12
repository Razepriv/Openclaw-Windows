using FluentAssertions;
using OpenClaw.Core.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class TalkModeSessionStateMachineTests
{
    [Fact]
    public void InitialState_IsIdle()
    {
        var session = new TalkModeSession();
        session.State.Should().Be(TalkModeSessionState.Idle);
        session.TurnsElapsed.Should().Be(0);
    }

    [Fact]
    public void OnStart_EntersListening()
    {
        var session = new TalkModeSession();
        var events = CollectEvents(session);
        session.OnStart();

        session.State.Should().Be(TalkModeSessionState.Listening);
        events.Should().Contain(e => e.Kind == TalkModeSessionEventKind.ListeningStarted);
    }

    [Fact]
    public void WakeDetected_FromListening_EntersCapturing()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");

        session.State.Should().Be(TalkModeSessionState.Capturing);
        session.ActiveSource.Should().Be(VoiceSource.WakeWord);
    }

    [Fact]
    public void PushToTalkStart_FromListening_EntersCapturing()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnPushToTalkStart();

        session.State.Should().Be(TalkModeSessionState.Capturing);
        session.ActiveSource.Should().Be(VoiceSource.PushToTalk);
    }

    [Fact]
    public void FinalTranscript_NonEmpty_EntersThinking()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("what time is it");

        session.State.Should().Be(TalkModeSessionState.Thinking);
        session.FinalTranscript.Should().Be("what time is it");
    }

    [Fact]
    public void FinalTranscript_Empty_MultiTurn_ReturnsToListening()
    {
        var session = new TalkModeSession { ContinueAfterReply = true, MaxTurnsPerSession = 5 };
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("");

        session.State.Should().Be(TalkModeSessionState.Listening);
    }

    [Fact]
    public void FinalTranscript_Empty_SingleTurn_Dismisses()
    {
        var session = new TalkModeSession { ContinueAfterReply = false };
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("");

        session.State.Should().Be(TalkModeSessionState.Idle);
    }

    [Fact]
    public void ChatDelta_WhileThinking_UpdatesPartialReply()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");

        session.OnChatDelta("It is ");
        session.OnChatDelta("It is 3 PM");

        session.State.Should().Be(TalkModeSessionState.Thinking);
        session.PartialReply.Should().Be("It is 3 PM");
    }

    [Fact]
    public void ChatFinal_EntersSpeaking_AndIncrementsTurn()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        session.OnChatFinal("Hi there");

        session.State.Should().Be(TalkModeSessionState.Speaking);
        session.FinalReply.Should().Be("Hi there");
        session.TurnsElapsed.Should().Be(1);
    }

    [Fact]
    public void ChatError_WhileThinking_Dismisses()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        var events = CollectEvents(session);

        session.OnChatError("model timeout");

        session.State.Should().Be(TalkModeSessionState.Idle);
        events.Should().Contain(e => e.Kind == TalkModeSessionEventKind.Error && e.Text == "model timeout");
    }

    [Fact]
    public void PlaybackCompleted_MultiTurn_ReturnsToListening()
    {
        var session = new TalkModeSession { ContinueAfterReply = true, MaxTurnsPerSession = 5 };
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        session.OnChatFinal("hi there");

        session.OnPlaybackCompleted();

        session.State.Should().Be(TalkModeSessionState.Listening);
    }

    [Fact]
    public void PlaybackCompleted_SingleTurn_EndsConversation()
    {
        var session = new TalkModeSession { ContinueAfterReply = false };
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        session.OnChatFinal("hi there");

        session.OnPlaybackCompleted();

        session.State.Should().Be(TalkModeSessionState.Idle);
    }

    [Fact]
    public void PlaybackCompleted_MaxTurnsReached_EndsConversation()
    {
        var session = new TalkModeSession { ContinueAfterReply = true, MaxTurnsPerSession = 1 };
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        session.OnChatFinal("hi there");  // turns = 1

        session.OnPlaybackCompleted();

        session.State.Should().Be(TalkModeSessionState.Idle, "hit the per-session turn cap");
    }

    [Fact]
    public void BargeIn_WhileSpeaking_ReturnsToCapturing()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        session.OnChatFinal("a long reply");
        session.State.Should().Be(TalkModeSessionState.Speaking);

        session.OnBargeIn();

        session.State.Should().Be(TalkModeSessionState.Capturing);
        session.PartialTranscript.Should().BeEmpty();
        session.FinalReply.Should().BeNull();
    }

    [Fact]
    public void OnStop_AnyState_ForcesIdle()
    {
        var session = new TalkModeSession();
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        session.OnStop();

        session.State.Should().Be(TalkModeSessionState.Idle);
        session.TurnsElapsed.Should().Be(0);
    }

    [Fact]
    public void InterTurnSilenceTimeout_WhileListening_EndsConversation()
    {
        var session = new TalkModeSession { ContinueAfterReply = true, MaxTurnsPerSession = 5 };
        session.OnStart();
        session.OnWakeDetected("jarvis");
        session.OnFinalTranscript("hello");
        session.OnChatFinal("hi");
        session.OnPlaybackCompleted();
        session.State.Should().Be(TalkModeSessionState.Listening);

        session.OnInterTurnSilenceTimeout();

        session.State.Should().Be(TalkModeSessionState.Idle);
    }

    private static List<TalkModeSessionEvent> CollectEvents(TalkModeSession session)
    {
        var events = new List<TalkModeSessionEvent>();
        session.Event += (_, e) => events.Add(e);
        return events;
    }
}
