using System.Text.Json;
using FluentAssertions;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Protocol;

public sealed class HelloOkTests
{
    [Fact]
    public void Deserialize_MinimalHelloOk_RoundTripsThroughResponseFrame()
    {
        const string json = """
        {
          "type": "res",
          "id": "1",
          "ok": true,
          "payload": {
            "type": "hello-ok",
            "protocol": 1,
            "server": { "version": "2026.4.11", "connId": "c1" },
            "features": { "methods": ["connect","sessions.list"], "events": ["tick"] },
            "snapshot": {},
            "policy": { "maxPayload": 1048576, "maxBufferedBytes": 8388608, "tickIntervalMs": 15000 }
          }
        }
        """;
        var frame = GatewayFrame.Parse(json);
        frame.Should().BeOfType<ResponseFrame>();

        var hello = ((ResponseFrame)frame!).Payload!.Deserialize<HelloOk>(ProtocolJson.Options);
        hello.Should().NotBeNull();
        hello!.Type.Should().Be("hello-ok");
        hello.Protocol.Should().Be(1);
        hello.Server.Version.Should().Be("2026.4.11");
        hello.Server.ConnId.Should().Be("c1");
        hello.Features.Methods.Should().Contain("sessions.list");
        hello.Features.Events.Should().Contain("tick");
        hello.Policy.MaxPayload.Should().Be(1_048_576);
        hello.Policy.TickIntervalMs.Should().Be(15_000);
        hello.Auth.Should().BeNull();
        hello.CanvasHostUrl.Should().BeNull();
    }

    [Fact]
    public void Deserialize_HelloOkWithAuth_PopulatesDeviceToken()
    {
        const string json = """
        {
          "type": "hello-ok",
          "protocol": 1,
          "server": { "version": "0.0.0", "connId": "c" },
          "features": { "methods": [], "events": [] },
          "snapshot": {},
          "auth": { "deviceToken": "tk-1", "role": "node", "scopes": ["node.invoke","sessions.list"] },
          "policy": { "maxPayload": 1, "maxBufferedBytes": 1, "tickIntervalMs": 1 }
        }
        """;
        var hello = JsonSerializer.Deserialize<HelloOk>(json, ProtocolJson.Options);
        hello.Should().NotBeNull();
        hello!.Auth.Should().NotBeNull();
        hello.Auth!.DeviceToken.Should().Be("tk-1");
        hello.Auth.Role.Should().Be("node");
        hello.Auth.Scopes.Should().Contain("node.invoke");
    }

    [Fact]
    public void Serialize_HelloOk_EmitsDiscriminatorLiteral()
    {
        var hello = new HelloOk
        {
            Protocol = 1,
            Server = new HelloServer { Version = "x", ConnId = "y" },
            Features = new HelloFeatures { Methods = Array.Empty<string>(), Events = Array.Empty<string>() },
            Policy = new HelloPolicy { MaxPayload = 1, MaxBufferedBytes = 1, TickIntervalMs = 1 },
        };
        var json = JsonSerializer.Serialize(hello, ProtocolJson.Options);
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("type").GetString().Should().Be("hello-ok");
    }
}
