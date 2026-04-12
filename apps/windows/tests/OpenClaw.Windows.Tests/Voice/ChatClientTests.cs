using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class ChatClientTests
{
    [Fact]
    public void MethodConstants_AreCorrect()
    {
        ChatClient.SendMethod.Should().Be("chat.send");
        ChatClient.AbortMethod.Should().Be("chat.abort");
    }

    [Fact]
    public void ChatSendRequest_Defaults_MatchMacOSBehavior()
    {
        var request = new ChatSendRequest { Message = "hello" };
        request.SessionKey.Should().Be("main");
        request.Thinking.Should().Be("low");
    }

    [Fact]
    public void ChatSendResult_Failure_FactoryPopulatesFields()
    {
        var result = ChatSendResult.Failure("BAD", "nope");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("BAD");
        result.ErrorMessage.Should().Be("nope");
        result.RunId.Should().BeNull();
    }

    [Fact]
    public void ChatSendResult_Success_FactoryPopulatesFields()
    {
        var result = ChatSendResult.Success("run-123", null);
        result.Ok.Should().BeTrue();
        result.RunId.Should().Be("run-123");
    }

    [Fact]
    public void ChatSendRequest_AllowsCustomSessionKey()
    {
        var request = new ChatSendRequest
        {
            Message = "hi",
            SessionKey = "agent:abc:main",
            Thinking = "high",
            IdempotencyKey = "fixed-key",
        };
        request.SessionKey.Should().Be("agent:abc:main");
        request.Thinking.Should().Be("high");
        request.IdempotencyKey.Should().Be("fixed-key");
    }
}
