using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class ChatEventTests
{
    [Fact]
    public void ExtractText_ContentArrayWithTextBlocks_JoinsWithNewline()
    {
        var message = JsonNode.Parse("""
        {
          "role": "assistant",
          "content": [
            { "type": "text", "text": "Hello there." },
            { "type": "text", "text": "How can I help?" }
          ]
        }
        """);
        var evt = new ChatEvent
        {
            RunId = "r",
            SessionKey = "main",
            Seq = 1,
            State = ChatEventState.Final,
            Message = message,
        };
        evt.ExtractText().Should().Be("Hello there.\nHow can I help?");
    }

    [Fact]
    public void ExtractText_ContentArrayWithNonTextBlocks_Ignored()
    {
        var message = JsonNode.Parse("""
        {
          "content": [
            { "type": "image", "url": "..." },
            { "type": "text", "text": "Just the text" }
          ]
        }
        """);
        var evt = new ChatEvent { RunId = "r", SessionKey = "main", Seq = 1, State = ChatEventState.Final, Message = message };
        evt.ExtractText().Should().Be("Just the text");
    }

    [Fact]
    public void ExtractText_FlatContentString_Works()
    {
        var message = JsonNode.Parse("""{ "content": "flat message" }""");
        var evt = new ChatEvent { RunId = "r", SessionKey = "main", Seq = 1, State = ChatEventState.Final, Message = message };
        evt.ExtractText().Should().Be("flat message");
    }

    [Fact]
    public void ExtractText_FlatTextString_Works()
    {
        var message = JsonNode.Parse("""{ "text": "just text" }""");
        var evt = new ChatEvent { RunId = "r", SessionKey = "main", Seq = 1, State = ChatEventState.Final, Message = message };
        evt.ExtractText().Should().Be("just text");
    }

    [Fact]
    public void ExtractText_NullMessage_ReturnsEmpty()
    {
        var evt = new ChatEvent { RunId = "r", SessionKey = "main", Seq = 1, State = ChatEventState.Final, Message = null };
        evt.ExtractText().Should().BeEmpty();
    }

    [Fact]
    public void ExtractText_UnknownShape_ReturnsEmpty()
    {
        var message = JsonNode.Parse("""{ "weird": 42 }""");
        var evt = new ChatEvent { RunId = "r", SessionKey = "main", Seq = 1, State = ChatEventState.Final, Message = message };
        evt.ExtractText().Should().BeEmpty();
    }
}
