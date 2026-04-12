using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Core.Canvas;
using OpenClaw.Core.Node;
using OpenClaw.Node.Handlers;

namespace OpenClaw.Windows.Tests.Phase4;

/// <summary>
/// Fake <see cref="ICanvasHost"/> recording every call for test assertions.
/// </summary>
internal sealed class FakeCanvasHost : ICanvasHost
{
    public bool IsVisible { get; private set; }
    public Uri? LastPresentedUrl { get; private set; }
    public Uri? LastNavigatedUrl { get; private set; }
    public string? LastEvaluatedScript { get; private set; }
    public int PresentCount { get; private set; }
    public int HideCount { get; private set; }
    public int NavigateCount { get; private set; }
    public int EvalCount { get; private set; }
    public int SnapshotCount { get; private set; }
    public bool ThrowOnNextCall { get; set; }

    public Task PresentAsync(Uri? url, CancellationToken cancellationToken)
    {
        MaybeThrow();
        IsVisible = true;
        LastPresentedUrl = url;
        PresentCount++;
        return Task.CompletedTask;
    }

    public Task HideAsync(CancellationToken cancellationToken)
    {
        MaybeThrow();
        IsVisible = false;
        HideCount++;
        return Task.CompletedTask;
    }

    public Task NavigateAsync(Uri url, CancellationToken cancellationToken)
    {
        MaybeThrow();
        LastNavigatedUrl = url;
        NavigateCount++;
        return Task.CompletedTask;
    }

    public Task<string> EvalAsync(string script, CancellationToken cancellationToken)
    {
        MaybeThrow();
        LastEvaluatedScript = script;
        EvalCount++;
        return Task.FromResult("\"ok\"");
    }

    public Task<byte[]> SnapshotAsync(CancellationToken cancellationToken)
    {
        MaybeThrow();
        SnapshotCount++;
        // Return minimal 8-byte PNG header so consumers see a non-empty buffer.
        return Task.FromResult(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
    }

    private void MaybeThrow()
    {
        if (!ThrowOnNextCall) return;
        ThrowOnNextCall = false;
        throw new InvalidOperationException("fake host error");
    }
}

public sealed class CanvasPresentHandlerTests
{
    private static NodeCommandContext Ctx() => new() { RequestId = "r" };

    [Fact]
    public async Task Present_WithUrl_ShowsWindowAndNavigates()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasPresentHandler(host, new CanvasConfig());
        var result = await handler.HandleAsync(JsonNode.Parse("""{"url":"https://example.com/"}"""), Ctx(), CancellationToken.None);
        result.Ok.Should().BeTrue();
        host.PresentCount.Should().Be(1);
        host.LastPresentedUrl.Should().Be(new Uri("https://example.com/"));
    }

    [Fact]
    public async Task Present_NoUrl_UsesHomeUrl()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasPresentHandler(host, new CanvasConfig { HomeUrl = "https://home.example/" });
        var result = await handler.HandleAsync(JsonNode.Parse("{}"), Ctx(), CancellationToken.None);
        result.Ok.Should().BeTrue();
        host.LastPresentedUrl.Should().Be(new Uri("https://home.example/"));
    }

    [Fact]
    public async Task Present_BlockedByAllowList_ReturnsUrlBlocked()
    {
        var host = new FakeCanvasHost();
        var config = new CanvasConfig { AllowedUrlPatterns = new() { "trusted.example" } };
        var handler = new CanvasPresentHandler(host, config);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"url":"https://evil.example/"}"""), Ctx(), CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("URL_BLOCKED");
        host.PresentCount.Should().Be(0);
    }

    [Fact]
    public async Task Present_InvalidUrl_ReturnsBadUrl()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasPresentHandler(host, new CanvasConfig());
        var result = await handler.HandleAsync(JsonNode.Parse("""{"url":"not a url"}"""), Ctx(), CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_URL");
    }
}

public sealed class CanvasHideHandlerTests
{
    [Fact]
    public async Task Hide_DelegatesToHost()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasHideHandler(host);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        host.HideCount.Should().Be(1);
    }
}

public sealed class CanvasNavigateHandlerTests
{
    [Fact]
    public async Task Navigate_GoodUrl_Delegates()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasNavigateHandler(host, new CanvasConfig());
        var result = await handler.HandleAsync(JsonNode.Parse("""{"url":"https://example.com/"}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        host.NavigateCount.Should().Be(1);
    }

    [Fact]
    public async Task Navigate_MissingUrl_ReturnsBadParams()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasNavigateHandler(host, new CanvasConfig());
        var result = await handler.HandleAsync(JsonNode.Parse("{}"), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Fact]
    public async Task Navigate_BlockedByAllowList_ReturnsUrlBlocked()
    {
        var host = new FakeCanvasHost();
        var config = new CanvasConfig { AllowedUrlPatterns = new() { "trusted.example" } };
        var handler = new CanvasNavigateHandler(host, config);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"url":"https://bad.example/"}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("URL_BLOCKED");
    }
}

public sealed class CanvasEvalHandlerTests
{
    [Fact]
    public async Task Eval_Delegates_AndReturnsResult()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasEvalHandler(host);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"script":"1+1"}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        host.EvalCount.Should().Be(1);
        host.LastEvaluatedScript.Should().Be("1+1");
    }

    [Fact]
    public async Task Eval_EmptyScript_ReturnsBadParams()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasEvalHandler(host);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"script":""}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }
}

public sealed class CanvasSnapshotHandlerTests
{
    [Fact]
    public async Task Snapshot_ReturnsPngBase64()
    {
        var host = new FakeCanvasHost();
        var handler = new CanvasSnapshotHandler(host);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        host.SnapshotCount.Should().Be(1);
        var value = result.Value!.AsObject();
        value["format"]!.GetValue<string>().Should().Be("png");
        value["sizeBytes"]!.GetValue<int>().Should().Be(8);
        value["base64"]!.GetValue<string>().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Snapshot_HostThrows_ReturnsSnapshotFailed()
    {
        var host = new FakeCanvasHost { ThrowOnNextCall = true };
        var handler = new CanvasSnapshotHandler(host);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("SNAPSHOT_FAILED");
    }
}
