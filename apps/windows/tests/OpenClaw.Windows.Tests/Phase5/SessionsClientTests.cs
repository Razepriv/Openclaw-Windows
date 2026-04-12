using FluentAssertions;
using OpenClaw.Core.Gateway;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Phase5;

public sealed class SessionsClientTests
{
    [Fact]
    public void Constructor_RejectsNullClient()
    {
        var act = () => new SessionsClient(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task ListAsync_WithDisposedTransport_ReturnsFailure()
    {
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var result = await client.ListAsync();
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task PreviewAsync_EmptyKeys_ReturnsOkWithEmptyPreviews()
    {
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var result = await client.PreviewAsync(Array.Empty<string>());
        // Empty keys short-circuit before transport.
        result.Ok.Should().BeTrue();
        result.Previews.Should().BeEmpty();
    }

    [Fact]
    public async Task PreviewAsync_NullKeys_Throws()
    {
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var act = async () => await client.PreviewAsync(null!);
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task PreviewAsync_WithKeysAndDisposedTransport_ReturnsFailure()
    {
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var result = await client.PreviewAsync(new[] { "main" }, limit: 5);
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task GetUsageAsync_WithDisposedTransport_ReturnsFailure()
    {
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var result = await client.GetUsageAsync();
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task GetUsageAsync_WithDateFilters_ReturnsFailureGracefully()
    {
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var result = await client.GetUsageAsync(
            startDate: "2026-04-01",
            endDate: "2026-04-30",
            limit: 50);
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
