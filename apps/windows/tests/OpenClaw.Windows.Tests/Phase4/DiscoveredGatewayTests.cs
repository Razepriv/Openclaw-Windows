using FluentAssertions;
using OpenClaw.Core.Discovery;

namespace OpenClaw.Windows.Tests.Phase4;

public sealed class DiscoveredGatewayTests
{
    [Fact]
    public void ToUri_Plaintext_ProducesWsScheme()
    {
        var gateway = new DiscoveredGateway
        {
            Id = "g1",
            DisplayName = "Lab",
            Host = "192.168.1.5",
            Port = 18789,
            Tls = false,
        };
        gateway.ToUri().Should().Be(new Uri("ws://192.168.1.5:18789/"));
    }

    [Fact]
    public void ToUri_Tls_ProducesWssScheme()
    {
        var gateway = new DiscoveredGateway
        {
            Id = "g2",
            DisplayName = "Secure",
            Host = "gateway.internal",
            Port = 443,
            Tls = true,
        };
        gateway.ToUri().Should().Be(new Uri("wss://gateway.internal:443/"));
    }

    [Fact]
    public void Defaults_LastSeenAt_IsNow()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        var gateway = new DiscoveredGateway
        {
            Id = "g",
            DisplayName = "x",
            Host = "h",
            Port = 1,
        };
        gateway.LastSeenAt.Should().BeAfter(before);
    }

    [Fact]
    public void TxtRecords_DefaultsToEmptyDictionary()
    {
        var gateway = new DiscoveredGateway
        {
            Id = "g",
            DisplayName = "x",
            Host = "h",
            Port = 1,
        };
        gateway.TxtRecords.Should().NotBeNull();
        gateway.TxtRecords.Should().BeEmpty();
    }
}

public sealed class BonjourConstantsTests
{
    [Fact]
    public void GatewayServiceType_IsOpenClawGw()
    {
        BonjourConstants.GatewayServiceType.Should().Be("_openclaw-gw._tcp");
    }

    [Fact]
    public void LocalDomain_HasTrailingDot()
    {
        BonjourConstants.LocalDomain.Should().Be("local.");
    }

    [Theory]
    [InlineData(null, "local.")]
    [InlineData("", "local.")]
    [InlineData("   ", "local.")]
    [InlineData("local", "local.")]
    [InlineData("local.", "local.")]
    [InlineData("example.com", "example.com.")]
    [InlineData("EXAMPLE.COM", "example.com.")]
    [InlineData("already.dotted.", "already.dotted.")]
    public void NormalizeServiceDomain_ProducesValidMdnsDomain(string? input, string expected)
    {
        BonjourConstants.NormalizeServiceDomain(input).Should().Be(expected);
    }
}
