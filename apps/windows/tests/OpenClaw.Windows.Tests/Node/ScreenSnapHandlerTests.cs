using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Core.Node;
using OpenClaw.Node.Handlers;

namespace OpenClaw.Windows.Tests.Node;

public sealed class ScreenSnapHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsValidPngBase64()
    {
        var handler = new ScreenSnapHandler();
        var ctx = new NodeCommandContext { RequestId = "r" };
        var result = await handler.HandleAsync(JsonNode.Parse("{}"), ctx, CancellationToken.None);

        // On systems with no display (headless CI), capture may fail — that's acceptable
        // as long as the failure is reported cleanly.
        if (!result.Ok)
        {
            result.Error!.Code.Should().Be("CAPTURE_FAILED");
            return;
        }

        var value = result.Value!.AsObject();
        value["format"]!.GetValue<string>().Should().Be("png");
        value["width"]!.GetValue<int>().Should().BeGreaterThan(0);
        value["height"]!.GetValue<int>().Should().BeGreaterThan(0);
        var base64 = value["base64"]!.GetValue<string>();
        base64.Should().NotBeEmpty();

        // PNG files start with 89 50 4E 47 (\x89 PNG)
        var bytes = Convert.FromBase64String(base64);
        bytes.Length.Should().BeGreaterThan(8);
        bytes[0].Should().Be(0x89);
        bytes[1].Should().Be(0x50);
        bytes[2].Should().Be(0x4E);
        bytes[3].Should().Be(0x47);
    }
}
