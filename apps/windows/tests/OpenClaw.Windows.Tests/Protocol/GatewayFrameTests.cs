using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Protocol;

public sealed class GatewayFrameTests
{
    [Fact]
    public void Serialize_RequestFrame_EmitsDiscriminator()
    {
        var frame = new RequestFrame
        {
            Id = "abc123",
            Method = "connect",
            Params = JsonNode.Parse("""{"k":1}"""),
        };

        var json = frame.Serialize();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        root.GetProperty("type").GetString().Should().Be("req");
        root.GetProperty("id").GetString().Should().Be("abc123");
        root.GetProperty("method").GetString().Should().Be("connect");
        root.GetProperty("params").GetProperty("k").GetInt32().Should().Be(1);
    }

    [Fact]
    public void Parse_ResponseFrame_WithOkTrue_CarriesPayload()
    {
        const string json = """{"type":"res","id":"x","ok":true,"payload":{"value":42}}""";
        var frame = GatewayFrame.Parse(json);

        frame.Should().BeOfType<ResponseFrame>();
        var res = (ResponseFrame)frame!;
        res.Id.Should().Be("x");
        res.Ok.Should().BeTrue();
        res.Payload!["value"]!.GetValue<int>().Should().Be(42);
        res.Error.Should().BeNull();
    }

    [Fact]
    public void Parse_ResponseFrame_WithError_CarriesErrorShape()
    {
        const string json = """
        {"type":"res","id":"y","ok":false,"error":{"code":"BOOM","message":"nope","retryable":true,"retryAfterMs":250}}
        """;
        var frame = GatewayFrame.Parse(json);

        var res = frame.Should().BeOfType<ResponseFrame>().Subject;
        res.Ok.Should().BeFalse();
        res.Error.Should().NotBeNull();
        res.Error!.Code.Should().Be("BOOM");
        res.Error.Message.Should().Be("nope");
        res.Error.Retryable.Should().BeTrue();
        res.Error.RetryAfterMs.Should().Be(250);
    }

    [Fact]
    public void Parse_EventFrame_ExtractsEventName()
    {
        const string json = """{"type":"event","event":"tick","payload":{"ts":123},"seq":7}""";
        var frame = GatewayFrame.Parse(json);

        var evt = frame.Should().BeOfType<EventFrame>().Subject;
        evt.Event.Should().Be("tick");
        evt.Seq.Should().Be(7);
        evt.Payload!["ts"]!.GetValue<long>().Should().Be(123);
    }

    [Fact]
    public void Parse_UnknownType_ReturnsNull()
    {
        const string json = """{"type":"not-a-frame","id":"x"}""";
        GatewayFrame.Parse(json).Should().BeNull();
    }

    [Fact]
    public void Parse_MalformedJson_ThrowsJsonException()
    {
        Action act = () => GatewayFrame.Parse("not json");
        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Serialize_OmitsNullProperties()
    {
        var frame = new RequestFrame { Id = "1", Method = "ping", Params = null };
        var json = frame.Serialize();
        json.Should().NotContain("\"params\"");
    }
}
