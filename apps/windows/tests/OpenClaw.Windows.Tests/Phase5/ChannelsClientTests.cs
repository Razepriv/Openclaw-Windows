using FluentAssertions;
using OpenClaw.Core.Gateway;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Phase5;

public sealed class ChannelsClientTests
{
    [Fact]
    public void Constructor_RejectsNullClient()
    {
        var act = () => new ChannelsClient(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task GetStatusAsync_WithDisposedTransport_ReturnsFailure()
    {
        var client = new ChannelsClient(await CreateDisposedClientAsync());
        var result = await client.GetStatusAsync();
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task GetStatusAsync_WithProbe_ReturnsFailureGracefully()
    {
        var client = new ChannelsClient(await CreateDisposedClientAsync());
        var result = await client.GetStatusAsync(probe: true);
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task LogoutAsync_WithEmptyChannel_Throws()
    {
        var client = new ChannelsClient(await CreateDisposedClientAsync());
        var act = async () => await client.LogoutAsync("");
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task LogoutAsync_WithDisposedTransport_ReturnsFailure()
    {
        var client = new ChannelsClient(await CreateDisposedClientAsync());
        var result = await client.LogoutAsync("slack", "primary");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task LogoutAsync_WithNullAccountId_ReturnsFailure()
    {
        // null accountId is legal — empty body. Transport is still disposed so still fails.
        var client = new ChannelsClient(await CreateDisposedClientAsync());
        var result = await client.LogoutAsync("telegram");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    private static async Task<GatewayClient> CreateDisposedClientAsync()
    {
        var options = new GatewayClientOptions
        {
            Endpoint = new Uri("ws://127.0.0.1:1"),
            Connect = new ConnectParams
            {
                MinProtocol = 1,
                MaxProtocol = 1,
                Client = new ConnectClientInfo
                {
                    Id = "test",
                    Version = "0",
                    Platform = "windows",
                    Mode = "node",
                },
            },
        };
        var client = new GatewayClient(options);
        await client.DisposeAsync();
        return client;
    }
}
