using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class TalkClientTests
{
    [Fact]
    public void MethodConstants_AreCorrect()
    {
        TalkClient.SpeakMethod.Should().Be("talk.speak");
        TalkClient.ConfigMethod.Should().Be("talk.config");
        TalkClient.ModeMethod.Should().Be("talk.mode");
    }

    [Fact]
    public void TalkSpeakRequest_RequiresText()
    {
        var request = new TalkSpeakRequest { Text = "hello world" };
        request.Text.Should().Be("hello world");
        request.VoiceId.Should().BeNull();
    }

    [Fact]
    public void TalkSpeakResult_Success_FactoryPopulatesFields()
    {
        var bytes = new byte[] { 0xFF, 0xFB, 0x10, 0x00 }; // fake MP3 header bytes
        var result = TalkSpeakResult.Success(bytes, "elevenlabs", "mp3_44100", "audio/mpeg", "mp3", true);

        result.Ok.Should().BeTrue();
        result.AudioBytes.Should().BeEquivalentTo(bytes);
        result.Provider.Should().Be("elevenlabs");
        result.MimeType.Should().Be("audio/mpeg");
    }

    [Fact]
    public void TalkSpeakResult_Failure_HasNoAudioBytes()
    {
        var result = TalkSpeakResult.Failure("synthesis_failed", "provider timed out");
        result.Ok.Should().BeFalse();
        result.AudioBytes.Should().BeNull();
        result.ErrorCode.Should().Be("synthesis_failed");
    }
}
