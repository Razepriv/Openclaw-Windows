using FluentAssertions;
using OpenClaw.Core.Update;

namespace OpenClaw.Windows.Tests.Phase8;

public sealed class AppcastReaderTests
{
    private const string RealisticFeed = """
<?xml version="1.0" standalone="yes"?>
<rss xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" version="2.0">
    <channel>
        <title>OpenClaw</title>
        <link>https://openclaw.ai/</link>
        <description>OpenClaw releases</description>
        <language>en</language>
        <item>
            <title>Version 2026.4.11</title>
            <sparkle:version>2026.4.11</sparkle:version>
            <sparkle:shortVersionString>2026.4.11</sparkle:shortVersionString>
            <sparkle:channel>stable</sparkle:channel>
            <sparkle:minimumSystemVersion>10.0.17763.0</sparkle:minimumSystemVersion>
            <description><![CDATA[<p>Bug fixes and improvements.</p>]]></description>
            <pubDate>Sat, 11 Apr 2026 10:00:00 +0000</pubDate>
            <enclosure
                url="https://openclaw.ai/downloads/openclaw-2026.4.11.msi"
                sparkle:version="2026.4.11"
                length="12345678"
                type="application/octet-stream"
                sparkle:sha256="abc123"/>
        </item>
        <item>
            <title>Version 2026.4.10</title>
            <sparkle:version>2026.4.10</sparkle:version>
            <sparkle:channel>stable</sparkle:channel>
            <description>Older release</description>
            <pubDate>Fri, 01 Apr 2026 10:00:00 +0000</pubDate>
            <enclosure
                url="https://openclaw.ai/downloads/openclaw-2026.4.10.msi"
                length="12000000"
                type="application/octet-stream"/>
        </item>
        <item>
            <title>Version 2026.5.0-beta</title>
            <sparkle:version>2026.5.0</sparkle:version>
            <sparkle:channel>beta</sparkle:channel>
            <description>Beta release</description>
            <enclosure
                url="https://openclaw.ai/downloads/openclaw-2026.5.0-beta.msi"
                length="13000000"
                type="application/octet-stream"/>
        </item>
    </channel>
</rss>
""";

    [Fact]
    public void Parse_EmptyString_Throws()
    {
        var act = () => AppcastReader.Parse("");
        act.Should().Throw<AppcastFormatException>()
            .WithMessage("*empty*");
    }

    [Fact]
    public void Parse_MalformedXml_Throws()
    {
        var act = () => AppcastReader.Parse("<rss><channel>");
        act.Should().Throw<AppcastFormatException>();
    }

    [Fact]
    public void Parse_NonRssRoot_Throws()
    {
        var act = () => AppcastReader.Parse("<feed/>");
        act.Should().Throw<AppcastFormatException>()
            .WithMessage("*<rss>*");
    }

    [Fact]
    public void Parse_MissingChannel_Throws()
    {
        var act = () => AppcastReader.Parse("<rss version=\"2.0\"></rss>");
        act.Should().Throw<AppcastFormatException>()
            .WithMessage("*<channel>*");
    }

    [Fact]
    public void Parse_RealisticFeed_PopulatesMetadata()
    {
        var appcast = AppcastReader.Parse(RealisticFeed);
        appcast.Title.Should().Be("OpenClaw");
        appcast.Link.Should().Be("https://openclaw.ai/");
        appcast.Language.Should().Be("en");
        appcast.Items.Should().HaveCount(3);
    }

    [Fact]
    public void Parse_RealisticFeed_FirstItem_HasAllFields()
    {
        var appcast = AppcastReader.Parse(RealisticFeed);
        var item = appcast.Items[0];
        item.Version.Should().Be("2026.4.11");
        item.ParsedVersion.Should().Be(new Version(2026, 4, 11));
        item.ShortVersion.Should().Be("2026.4.11");
        item.Channel.Should().Be("stable");
        item.Title.Should().Be("Version 2026.4.11");
        item.MinimumSystemVersion.Should().Be("10.0.17763.0");
        item.DownloadUrl.Should().Be("https://openclaw.ai/downloads/openclaw-2026.4.11.msi");
        item.DownloadLength.Should().Be(12345678);
        item.DownloadMimeType.Should().Be("application/octet-stream");
        item.Sha256.Should().Be("abc123");
        item.PublishedAt.Should().NotBeNull();
        item.ReleaseNotesHtml.Should().Contain("Bug fixes");
    }

    [Fact]
    public void ItemsForChannel_Stable_ExcludesBeta()
    {
        var appcast = AppcastReader.Parse(RealisticFeed);
        var stable = appcast.ItemsForChannel("stable");
        stable.Should().HaveCount(2);
        stable.Should().OnlyContain(i => i.Channel == "stable");
    }

    [Fact]
    public void ItemsForChannel_Beta_OnlyBetaEntries()
    {
        var appcast = AppcastReader.Parse(RealisticFeed);
        var beta = appcast.ItemsForChannel("beta");
        beta.Should().HaveCount(1);
        beta[0].Version.Should().Be("2026.5.0");
    }

    [Fact]
    public void LatestForChannel_Stable_ReturnsNewestByVersion()
    {
        var appcast = AppcastReader.Parse(RealisticFeed);
        var latest = appcast.LatestForChannel("stable");
        latest.Should().NotBeNull();
        latest!.Version.Should().Be("2026.4.11");
    }

    [Fact]
    public void LatestForChannel_UnknownChannel_ReturnsNull()
    {
        var appcast = AppcastReader.Parse(RealisticFeed);
        appcast.LatestForChannel("nightly").Should().BeNull();
    }

    [Fact]
    public void Parse_ItemWithoutSparkleVersion_FallsBackToEnclosureAttribute()
    {
        var xml = """
<rss xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" version="2.0">
    <channel>
        <title>Test</title>
        <item>
            <title>Version 1.2.3</title>
            <enclosure url="https://example/foo.msi"
                       sparkle:version="1.2.3"
                       length="100"
                       type="application/octet-stream"/>
        </item>
    </channel>
</rss>
""";
        var appcast = AppcastReader.Parse(xml);
        appcast.Items.Should().ContainSingle();
        appcast.Items[0].Version.Should().Be("1.2.3");
    }

    [Fact]
    public void Parse_EmptyChannel_ReturnsEmptyItems()
    {
        var xml = "<rss version=\"2.0\"><channel><title>x</title></channel></rss>";
        var appcast = AppcastReader.Parse(xml);
        appcast.Items.Should().BeEmpty();
    }
}
