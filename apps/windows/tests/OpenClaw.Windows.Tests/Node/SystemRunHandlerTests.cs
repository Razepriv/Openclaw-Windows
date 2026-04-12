using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Core.Node;
using OpenClaw.Node.Handlers;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Windows.Tests.Node;

public sealed class SystemRunHandlerTests
{
    [Fact]
    public async Task Handle_EchoHello_ReturnsExitCodeZeroAndCapturesStdout()
    {
        var handler = new SystemRunHandler();
        var ctx = new NodeCommandContext { RequestId = "r" };
        var parameters = JsonNode.Parse("""{"command":"echo hello"}""");

        var result = await handler.HandleAsync(parameters, ctx, CancellationToken.None);

        result.Ok.Should().BeTrue();
        var value = result.Value!.AsObject();
        value["exitCode"]!.GetValue<int>().Should().Be(0);
        value["stdout"]!.GetValue<string>().Trim().Should().Be("hello");
    }

    [Fact]
    public async Task Handle_EmptyCommand_ReturnsBadParams()
    {
        var handler = new SystemRunHandler();
        var ctx = new NodeCommandContext { RequestId = "r" };
        var parameters = JsonNode.Parse("""{"command":""}""");

        var result = await handler.HandleAsync(parameters, ctx, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Fact]
    public async Task Handle_NonZeroExit_ReturnsOkTrueWithNonZeroExitCode()
    {
        // system.run returns ok=true whenever the process ran to completion. The exit code
        // is part of the payload, not an error.
        var handler = new SystemRunHandler();
        var ctx = new NodeCommandContext { RequestId = "r" };
        var parameters = JsonNode.Parse("""{"command":"exit 3"}""");

        var result = await handler.HandleAsync(parameters, ctx, CancellationToken.None);
        result.Ok.Should().BeTrue();
        result.Value!["exitCode"]!.GetValue<int>().Should().Be(3);
    }

    [Fact]
    public async Task Handle_TimeoutMs_EnforcesDeadline()
    {
        var handler = new SystemRunHandler();
        var ctx = new NodeCommandContext { RequestId = "r" };
        // ping -n 10 127.0.0.1 takes ~9 seconds; we cap at 300 ms to force a timeout.
        var parameters = JsonNode.Parse("""{"command":"ping -n 10 127.0.0.1","timeoutMs":300}""");

        var result = await handler.HandleAsync(parameters, ctx, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("TIMEOUT");
    }

    [Fact]
    public async Task Handle_WithWorkingDirectory_RunsInThatDirectory()
    {
        var handler = new SystemRunHandler();
        var ctx = new NodeCommandContext { RequestId = "r" };
        var tmp = Path.Combine(Path.GetTempPath(), "openclaw-sysrun-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var parameters = JsonNode.Parse($$"""{"command":"cd","workingDirectory":{{JsonValue.Create(tmp)!.ToJsonString()}}}""");
            var result = await handler.HandleAsync(parameters, ctx, CancellationToken.None);
            result.Ok.Should().BeTrue();
            result.Value!["stdout"]!.GetValue<string>().Trim().Should().StartWith(tmp);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }
}
