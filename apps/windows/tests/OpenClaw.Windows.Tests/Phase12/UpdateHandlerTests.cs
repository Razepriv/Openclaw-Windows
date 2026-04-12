using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Core.Node;
using OpenClaw.Core.Update;
using OpenClaw.Node.Handlers;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Windows.Tests.Phase12;

public sealed class UpdateCheckHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult("<rss version='2.0'><channel><title>x</title></channel></rss>"));
        var handler = new UpdateCheckHandler(checker);
        handler.Command.Should().Be("update.check");
        handler.Descriptor.Interactive.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_FeedReturnsNoItems_ReturnsStatus()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult("<rss version='2.0'><channel><title>x</title></channel></rss>"));
        var handler = new UpdateCheckHandler(checker);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        result.Value!["status"]!.GetValue<string>().Should().Be("noitems");
        result.Value!["isUpdateAvailable"]!.GetValue<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_FeedThrows_ReturnsFailure()
    {
        var checker = new UpdateChecker((_, _) => throw new InvalidOperationException("boom"));
        var handler = new UpdateCheckHandler(checker);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        result.Value!["status"]!.GetValue<string>().Should().Be("failed");
    }
}

public sealed class UpdateDownloadHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult(""));
        var downloader = new UpdateDownloader((_, _) => Task.FromResult<Stream>(new MemoryStream()), Path.GetTempPath());
        var handler = new UpdateDownloadHandler(checker, downloader);
        handler.Command.Should().Be("update.download");
    }

    [Fact]
    public async Task HandleAsync_NoUpdate_ReturnsNoUpdateFailure()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult("<rss version='2.0'><channel><title>x</title></channel></rss>"));
        var downloader = new UpdateDownloader((_, _) => Task.FromResult<Stream>(new MemoryStream()), Path.GetTempPath());
        var handler = new UpdateDownloadHandler(checker, downloader);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("NO_UPDATE");
    }
}

public sealed class UpdateApplyHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var applier = new FakeUpdateApplier();
        var handler = new UpdateApplyHandler(applier);
        handler.Command.Should().Be("update.apply");
        handler.Descriptor.Interactive.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_MissingFilePath_ReturnsBadParams()
    {
        var applier = new FakeUpdateApplier();
        var handler = new UpdateApplyHandler(applier);
        var result = await handler.HandleAsync(new JsonObject(), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Fact]
    public async Task HandleAsync_NonexistentFile_ReturnsNotFound()
    {
        var applier = new FakeUpdateApplier();
        var handler = new UpdateApplyHandler(applier);
        var node = new JsonObject { ["filePath"] = Path.Combine(Path.GetTempPath(), "nonexistent-" + Guid.NewGuid().ToString("N")) };
        var result = await handler.HandleAsync(node, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task HandleAsync_ValidFile_CallsApplier()
    {
        var applier = new FakeUpdateApplier();
        var handler = new UpdateApplyHandler(applier);
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempFile, new byte[] { 1, 2, 3 });
            var node = new JsonObject { ["filePath"] = tempFile };
            var result = await handler.HandleAsync(node, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
            result.Ok.Should().BeTrue();
            result.Value!["scheduled"]!.GetValue<bool>().Should().BeTrue();
            applier.LastStagedPath.Should().Be(tempFile);
        }
        finally
        {
            try { File.Delete(tempFile); } catch { }
        }
    }

    private sealed class FakeUpdateApplier : IUpdateApplier
    {
        public string? LastStagedPath { get; private set; }

        public UpdateApplyResult ScheduleApply(string stagedFilePath)
        {
            LastStagedPath = stagedFilePath;
            return UpdateApplyResult.Success("/tmp/helper.ps1", 9999);
        }
    }
}
