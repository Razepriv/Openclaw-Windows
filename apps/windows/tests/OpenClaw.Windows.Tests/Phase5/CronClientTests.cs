using FluentAssertions;
using OpenClaw.Core.Gateway;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Phase5;

public sealed class CronClientTests
{
    [Fact]
    public void Constructor_RejectsNullClient()
    {
        var act = () => new CronClient(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task ListAsync_WithDisposedTransport_ReturnsTransportFailure()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        var result = await cron.ListAsync();
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
        result.Jobs.Should().BeEmpty();
    }

    [Fact]
    public async Task AddAsync_WithNullCreate_Throws()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        var act = async () => await cron.AddAsync(null!);
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task RemoveAsync_WithEmptyId_Throws()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        var act = async () => await cron.RemoveAsync("");
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task UpdateAsync_WithEmptyJobId_Throws()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        var act = async () => await cron.UpdateAsync("", new CronJobPatch());
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task RunAsync_WithDisposedTransport_ReturnsTransportFailure()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        var result = await cron.RunAsync("job-1");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task UpdateAsync_WithDisposedTransport_ReturnsTransportFailure()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        var patch = new CronJobPatch { Enabled = false };
        var result = await cron.UpdateAsync("job-1", patch);
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task AddAsync_WithInvalidSchedule_ThrowsOnSerialize()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        // Schedule with kind=every but no EveryMs → serialize should throw.
        var create = new CronJobCreate
        {
            Name = "bad",
            Schedule = new CronSchedule { Kind = "every" },
            Payload = CronPayload.AgentTurn("hi"),
        };
        var act = async () => await cron.AddAsync(create);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task AddAsync_WithUnknownScheduleKind_Throws()
    {
        var cron = new CronClient(await CreateDisposedClientAsync());
        var create = new CronJobCreate
        {
            Name = "bad",
            Schedule = new CronSchedule { Kind = "nonsense" },
            Payload = CronPayload.AgentTurn("hi"),
        };
        var act = async () => await cron.AddAsync(create);
        await act.Should().ThrowAsync<InvalidOperationException>();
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
