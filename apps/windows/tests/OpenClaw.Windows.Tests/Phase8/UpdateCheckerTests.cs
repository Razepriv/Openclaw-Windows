using FluentAssertions;
using OpenClaw.Core.Update;

namespace OpenClaw.Windows.Tests.Phase8;

public sealed class UpdateCheckerTests
{
    private const string FeedWithNewerStable = """
<?xml version="1.0"?>
<rss xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" version="2.0">
  <channel>
    <title>OpenClaw</title>
    <item>
      <sparkle:version>2026.5.0</sparkle:version>
      <sparkle:channel>stable</sparkle:channel>
      <description>Newer</description>
      <enclosure url="https://example/openclaw.msi" length="1" type="application/octet-stream"/>
    </item>
  </channel>
</rss>
""";

    [Fact]
    public async Task CheckAsync_NullCurrentVersion_Throws()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult(FeedWithNewerStable));
        var act = async () => await checker.CheckAsync("https://feed", null!);
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task CheckAsync_EmptyFeedUrl_ReturnsBadFeedFailure()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult("whatever"));
        var result = await checker.CheckAsync("", new Version(1, 0));
        result.Status.Should().Be(UpdateCheckStatus.Failed);
        result.ErrorCode.Should().Be("BAD_FEED_URL");
    }

    [Fact]
    public async Task CheckAsync_TransportFailure_ReturnsTransportFailure()
    {
        var checker = new UpdateChecker((_, _) => throw new InvalidOperationException("boom"));
        var result = await checker.CheckAsync("https://feed", new Version(1, 0));
        result.Status.Should().Be(UpdateCheckStatus.Failed);
        result.ErrorCode.Should().Be("TRANSPORT");
        result.ErrorMessage.Should().Be("boom");
    }

    [Fact]
    public async Task CheckAsync_MalformedXml_ReturnsFormatFailure()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult("<rss><channel>"));
        var result = await checker.CheckAsync("https://feed", new Version(1, 0));
        result.Status.Should().Be(UpdateCheckStatus.Failed);
        result.ErrorCode.Should().Be("FORMAT");
    }

    [Fact]
    public async Task CheckAsync_NewerStableVersion_ReturnsUpdateAvailable()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult(FeedWithNewerStable));
        var result = await checker.CheckAsync("https://feed", new Version(2026, 4, 11), "stable");
        result.Status.Should().Be(UpdateCheckStatus.UpdateAvailable);
        result.IsUpdateAvailable.Should().BeTrue();
        result.LatestItem!.Version.Should().Be("2026.5.0");
        result.Channel.Should().Be("stable");
    }

    [Fact]
    public async Task CheckAsync_EqualVersion_ReturnsUpToDate()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult(FeedWithNewerStable));
        var result = await checker.CheckAsync("https://feed", new Version(2026, 5, 0), "stable");
        result.Status.Should().Be(UpdateCheckStatus.UpToDate);
        result.IsUpdateAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task CheckAsync_OlderInstalled_ReturnsUpdateAvailable()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult(FeedWithNewerStable));
        var result = await checker.CheckAsync("https://feed", new Version(2025, 1, 1), "stable");
        result.IsUpdateAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task CheckAsync_ChannelNotPresent_ReturnsNoItems()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult(FeedWithNewerStable));
        var result = await checker.CheckAsync("https://feed", new Version(1, 0), "dev");
        result.Status.Should().Be(UpdateCheckStatus.NoItems);
    }

    [Fact]
    public async Task CheckAsync_EmptyChannelDefaultsToStable()
    {
        var checker = new UpdateChecker((_, _) => Task.FromResult(FeedWithNewerStable));
        var result = await checker.CheckAsync("https://feed", new Version(1, 0), "");
        // Empty channel falls through the normalization path to "stable".
        result.Channel.Should().Be("stable");
        result.IsUpdateAvailable.Should().BeTrue();
    }

    [Fact]
    public void IsNewer_ParsedVersion_Compares()
    {
        var item = new AppcastItem
        {
            Version = "2026.5.0",
            ParsedVersion = new Version(2026, 5, 0),
        };
        UpdateChecker.IsNewer(item, new Version(2026, 4, 11)).Should().BeTrue();
        UpdateChecker.IsNewer(item, new Version(2026, 5, 0)).Should().BeFalse();
        UpdateChecker.IsNewer(item, new Version(2027, 1, 0)).Should().BeFalse();
    }

    [Fact]
    public void IsNewer_UnparsableFallsBackToStringCompare()
    {
        var item = new AppcastItem
        {
            Version = "zzz",
        };
        UpdateChecker.IsNewer(item, new Version(1, 0)).Should().BeTrue();
    }

    [Fact]
    public void IsNewer_EmptyVersion_ReturnsFalse()
    {
        var item = new AppcastItem { Version = "" };
        UpdateChecker.IsNewer(item, new Version(1, 0)).Should().BeFalse();
    }
}

public sealed class UpdateCheckResultFactoriesTests
{
    [Fact]
    public void UpToDate_Factory_PopulatesFields()
    {
        var result = UpdateCheckResult.UpToDate(new Version(1, 0), "stable", null);
        result.Status.Should().Be(UpdateCheckStatus.UpToDate);
        result.IsUpdateAvailable.Should().BeFalse();
    }

    [Fact]
    public void Available_Factory_PopulatesFields()
    {
        var item = new AppcastItem { Version = "2" };
        var result = UpdateCheckResult.Available(new Version(1, 0), "stable", item);
        result.Status.Should().Be(UpdateCheckStatus.UpdateAvailable);
        result.IsUpdateAvailable.Should().BeTrue();
        result.LatestItem.Should().Be(item);
    }

    [Fact]
    public void Failure_Factory_PopulatesErrorFields()
    {
        var result = UpdateCheckResult.Failure(new Version(1, 0), "stable", "BAD", "oops");
        result.Status.Should().Be(UpdateCheckStatus.Failed);
        result.ErrorCode.Should().Be("BAD");
        result.ErrorMessage.Should().Be("oops");
    }

    [Fact]
    public void NoItems_Factory_PopulatesFields()
    {
        var result = UpdateCheckResult.NoItems(new Version(1, 0), "stable");
        result.Status.Should().Be(UpdateCheckStatus.NoItems);
    }
}
