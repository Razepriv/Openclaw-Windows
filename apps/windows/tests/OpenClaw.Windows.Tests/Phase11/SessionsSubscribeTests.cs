using FluentAssertions;
using OpenClaw.Core.Gateway;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Phase11;

/// <summary>
/// Post-Phase-11 audit fix: the Sessions window's live refresh only
/// works if the Windows client explicitly calls
/// <c>sessions.subscribe</c> after each reconnect, because the
/// gateway broadcasts <c>sessions.changed</c> events only to
/// explicitly-subscribed connection ids. These tests verify the new
/// <see cref="SessionsClient.SubscribeAsync"/> method swallows
/// failures silently (best-effort semantics) so a subscribe
/// round-trip never kills the connection loop.
/// </summary>
public sealed class SessionsSubscribeTests
{
    [Fact]
    public void SessionsCommands_Subscribe_HasCanonicalName()
    {
        SessionsCommands.Subscribe.Should().Be("sessions.subscribe");
    }

    [Fact]
    public async Task SubscribeAsync_WithDisposedTransport_DoesNotThrow()
    {
        // The method is best-effort — if the underlying transport is
        // torn down (typical mid-reconnect) we should not propagate
        // the exception out of the connection loop.
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var act = async () => await client.SubscribeAsync();
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task SubscribeAsync_CompletesQuickly()
    {
        // Best-effort semantics: the method must never hang, even when
        // the transport is dead. The reconnect loop calls this on
        // every successful connect and any delay here stalls the
        // whole event pipeline.
        var client = new SessionsClient(await CreateDisposedClientAsync());
        var task = client.SubscribeAsync();
        var winner = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(2)));
        winner.Should().Be(task, "SubscribeAsync must complete within 2 seconds on a dead transport");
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
