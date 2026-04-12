using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Core.Node;
using OpenClaw.Node.Handlers;

namespace OpenClaw.Windows.Tests.Phase6;

public sealed class SystemOpenUrlHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var handler = new SystemOpenUrlHandler();
        handler.Command.Should().Be("system.open_url");
        handler.Descriptor.Name.Should().Be("system.open_url");
        handler.Descriptor.Interactive.Should().BeFalse();
    }

    [Fact]
    public async Task MissingParams_ReturnsBadParams()
    {
        var handler = new SystemOpenUrlHandler();
        var result = await handler.HandleAsync(null, Context(), CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Fact]
    public async Task EmptyUrl_ReturnsBadParams()
    {
        var handler = new SystemOpenUrlHandler();
        var result = await handler.HandleAsync(JsonNode.Parse("""{"url":""}"""), Context(), CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Theory]
    [InlineData("mailto:test@example.com")]
    [InlineData("file:///C:/Windows")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not-a-url")]
    [InlineData("ftp://files.example.com/")]
    public async Task NonHttpUrl_IsRejected(string badUrl)
    {
        var handler = new SystemOpenUrlHandler();
        var node = new JsonObject { ["url"] = badUrl };
        var result = await handler.HandleAsync(node, Context(), CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_URL");
    }

    private static NodeCommandContext Context() => new() { RequestId = "test" };
}

public sealed class SystemOpenFileHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var handler = new SystemOpenFileHandler();
        handler.Command.Should().Be("system.open_file");
    }

    [Fact]
    public async Task MissingParams_ReturnsBadParams()
    {
        var handler = new SystemOpenFileHandler();
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Fact]
    public async Task NonexistentPath_ReturnsNotFound()
    {
        var handler = new SystemOpenFileHandler();
        var phantom = Path.Combine(Path.GetTempPath(), "openclaw-nonexistent-" + Guid.NewGuid().ToString("N") + ".txt");
        var node = new JsonObject { ["path"] = phantom };
        var result = await handler.HandleAsync(node, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("NOT_FOUND");
    }
}

public sealed class SystemRevealHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var handler = new SystemRevealHandler();
        handler.Command.Should().Be("system.reveal");
    }

    [Fact]
    public async Task MissingParams_ReturnsBadParams()
    {
        var handler = new SystemRevealHandler();
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Fact]
    public async Task NonexistentPath_ReturnsNotFound()
    {
        var handler = new SystemRevealHandler();
        var phantom = Path.Combine(Path.GetTempPath(), "openclaw-nonexistent-" + Guid.NewGuid().ToString("N"));
        var node = new JsonObject { ["path"] = phantom };
        var result = await handler.HandleAsync(node, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("NOT_FOUND");
    }
}

public sealed class SystemLockHandlerDescriptorTests
{
    [Fact]
    public void Descriptor_ExposesExpectedMetadata()
    {
        var handler = new SystemLockHandler();
        handler.Command.Should().Be("system.lock");
        handler.Descriptor.Name.Should().Be("system.lock");
        handler.Descriptor.Interactive.Should().BeFalse();
    }
}

public sealed class SystemSleepHandlerDescriptorTests
{
    [Fact]
    public void Descriptor_ExposesExpectedMetadata()
    {
        var handler = new SystemSleepHandler();
        handler.Command.Should().Be("system.sleep");
        handler.Descriptor.Name.Should().Be("system.sleep");
    }
}
