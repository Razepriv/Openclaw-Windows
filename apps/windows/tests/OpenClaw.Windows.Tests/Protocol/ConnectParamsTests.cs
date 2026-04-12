using System.Text.Json;
using FluentAssertions;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Protocol;

public sealed class ConnectParamsTests
{
    [Fact]
    public void Serialize_MinimalConnectParams_EmitsExpectedShape()
    {
        var connect = new ConnectParams
        {
            MinProtocol = 1,
            MaxProtocol = 1,
            Client = new ConnectClientInfo
            {
                Id = "abcd",
                Version = "1.0.0",
                Platform = "windows",
                Mode = "node",
            },
            Role = "node",
        };

        var json = JsonSerializer.Serialize(connect, ProtocolJson.Options);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        root.GetProperty("minProtocol").GetInt32().Should().Be(1);
        root.GetProperty("maxProtocol").GetInt32().Should().Be(1);
        root.GetProperty("role").GetString().Should().Be("node");

        var client = root.GetProperty("client");
        client.GetProperty("id").GetString().Should().Be("abcd");
        client.GetProperty("mode").GetString().Should().Be("node");
        client.GetProperty("platform").GetString().Should().Be("windows");
    }

    [Fact]
    public void Serialize_ConnectParams_OmitsNullOptionalFields()
    {
        var connect = new ConnectParams
        {
            MinProtocol = 1,
            MaxProtocol = 1,
            Client = new ConnectClientInfo { Id = "x", Version = "1", Platform = "windows", Mode = "node" },
        };
        var json = JsonSerializer.Serialize(connect, ProtocolJson.Options);
        json.Should().NotContain("\"device\"");
        json.Should().NotContain("\"auth\"");
        json.Should().NotContain("\"locale\"");
    }

    [Fact]
    public void Roundtrip_ConnectParamsWithAuth_PreservesToken()
    {
        var original = new ConnectParams
        {
            MinProtocol = 1,
            MaxProtocol = 1,
            Client = new ConnectClientInfo { Id = "x", Version = "1", Platform = "windows", Mode = "node" },
            Auth = new ConnectAuthInfo { Token = "bearer-xyz" },
        };
        var json = JsonSerializer.Serialize(original, ProtocolJson.Options);
        var parsed = JsonSerializer.Deserialize<ConnectParams>(json, ProtocolJson.Options);
        parsed.Should().NotBeNull();
        parsed!.Auth!.Token.Should().Be("bearer-xyz");
    }
}
