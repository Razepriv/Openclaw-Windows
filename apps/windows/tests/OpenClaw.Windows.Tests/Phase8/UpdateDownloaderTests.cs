using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using OpenClaw.Core.Update;

namespace OpenClaw.Windows.Tests.Phase8;

public sealed class UpdateDownloaderTests : IDisposable
{
    private readonly string _tempDir;

    public UpdateDownloaderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-updates-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void DeriveFileName_EmptyUrl_ReturnsDefault()
    {
        var item = new AppcastItem { Version = "1.0", DownloadUrl = "" };
        UpdateDownloader.DeriveFileName(item).Should().Be("openclaw-update.bin");
    }

    [Fact]
    public void DeriveFileName_HttpsWithFilename_PrefixesVersion()
    {
        var item = new AppcastItem
        {
            Version = "2026.5.0",
            DownloadUrl = "https://openclaw.ai/downloads/openclaw-2026.5.0.msi",
        };
        UpdateDownloader.DeriveFileName(item).Should().Be("openclaw-2026.5.0-openclaw-2026.5.0.msi");
    }

    [Fact]
    public void DeriveFileName_UrlWithNoSegment_ReturnsDefault()
    {
        var item = new AppcastItem { Version = "1.0", DownloadUrl = "https://openclaw.ai/" };
        UpdateDownloader.DeriveFileName(item).Should().Be("openclaw-update.bin");
    }

    [Fact]
    public void DeriveFileName_MalformedUrl_ReturnsDefault()
    {
        var item = new AppcastItem { Version = "1.0", DownloadUrl = "not a url" };
        UpdateDownloader.DeriveFileName(item).Should().Be("openclaw-update.bin");
    }

    [Fact]
    public async Task DownloadAsync_MissingUrl_ReturnsNoUrlFailure()
    {
        var downloader = new UpdateDownloader(
            (_, _) => Task.FromResult<Stream>(new MemoryStream()),
            _tempDir);
        var item = new AppcastItem { Version = "1.0" };
        var result = await downloader.DownloadAsync(item);
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("NO_URL");
    }

    [Fact]
    public async Task DownloadAsync_WritesFileAndHashMatches()
    {
        var payload = Encoding.UTF8.GetBytes("this is an installer payload");
        var expectedHash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var downloader = new UpdateDownloader(
            (_, _) => Task.FromResult<Stream>(new MemoryStream(payload)),
            _tempDir);
        var item = new AppcastItem
        {
            Version = "1.0",
            DownloadUrl = "https://example/openclaw-1.0.msi",
            DownloadLength = payload.Length,
            Sha256 = expectedHash,
        };
        var result = await downloader.DownloadAsync(item);
        result.Ok.Should().BeTrue();
        result.FilePath.Should().NotBeNull();
        File.Exists(result.FilePath!).Should().BeTrue();
        File.ReadAllBytes(result.FilePath!).Should().Equal(payload);
        result.Sha256.Should().Be(expectedHash);
        result.Length.Should().Be(payload.Length);
    }

    [Fact]
    public async Task DownloadAsync_HashMismatch_DeletesFileAndFails()
    {
        var payload = new byte[64];
        var downloader = new UpdateDownloader(
            (_, _) => Task.FromResult<Stream>(new MemoryStream(payload)),
            _tempDir);
        var item = new AppcastItem
        {
            Version = "1.0",
            DownloadUrl = "https://example/foo.msi",
            Sha256 = "deadbeef",
        };
        var result = await downloader.DownloadAsync(item);
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("HASH_MISMATCH");
        // Downloaded file should have been cleaned up.
        Directory.EnumerateFiles(_tempDir).Should().BeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_WithoutHash_SkipsVerification()
    {
        var payload = new byte[128];
        var downloader = new UpdateDownloader(
            (_, _) => Task.FromResult<Stream>(new MemoryStream(payload)),
            _tempDir);
        var item = new AppcastItem
        {
            Version = "1.0",
            DownloadUrl = "https://example/foo.msi",
        };
        var result = await downloader.DownloadAsync(item);
        result.Ok.Should().BeTrue();
        result.Sha256.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task DownloadAsync_TransportFailure_ReturnsTransportFailure()
    {
        var downloader = new UpdateDownloader(
            (_, _) => throw new HttpRequestException("down"),
            _tempDir);
        var item = new AppcastItem
        {
            Version = "1.0",
            DownloadUrl = "https://example/foo.msi",
        };
        var result = await downloader.DownloadAsync(item);
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public async Task DownloadAsync_ReportsProgress()
    {
        var payload = new byte[81920 * 4]; // 320 KB, ~4 progress ticks
        var downloader = new UpdateDownloader(
            (_, _) => Task.FromResult<Stream>(new MemoryStream(payload)),
            _tempDir);
        var item = new AppcastItem
        {
            Version = "1.0",
            DownloadUrl = "https://example/foo.msi",
            DownloadLength = payload.Length,
        };
        var progressReports = new List<UpdateDownloadProgress>();
        var progress = new Progress<UpdateDownloadProgress>(progressReports.Add);
        var result = await downloader.DownloadAsync(item, progress);
        result.Ok.Should().BeTrue();
        // Progress callback is async so we can't guarantee count, but at
        // least one report should have fired before completion.
        progressReports.Count.Should().BeGreaterThan(0);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}

public sealed class UpdateConfigTests
{
    [Fact]
    public void Defaults_AreSensible()
    {
        var cfg = new UpdateConfig();
        cfg.Enabled.Should().BeTrue();
        cfg.FeedUrl.Should().NotBeNullOrEmpty();
        cfg.Channel.Should().Be("stable");
        cfg.CheckIntervalHours.Should().Be(6.0);
        cfg.NotifyOnly.Should().BeTrue();
        cfg.SkippedVersion.Should().BeNull();
    }

    [Fact]
    public void Normalize_ClampsCheckInterval()
    {
        var cfg = new UpdateConfig { CheckIntervalHours = 0.1 };
        cfg.Normalize();
        cfg.CheckIntervalHours.Should().Be(0.5);

        cfg.CheckIntervalHours = 1000;
        cfg.Normalize();
        cfg.CheckIntervalHours.Should().Be(168);
    }

    [Fact]
    public void Normalize_RestoresDefaultFeedUrlWhenBlank()
    {
        var cfg = new UpdateConfig { FeedUrl = "" };
        cfg.Normalize();
        cfg.FeedUrl.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Normalize_RestoresDefaultChannelWhenBlank()
    {
        var cfg = new UpdateConfig { Channel = "" };
        cfg.Normalize();
        cfg.Channel.Should().Be("stable");
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var cfg = new UpdateConfig { FeedUrl = "https://x", SkippedVersion = "1.2.3" };
        var copy = cfg.Clone();
        copy.Should().NotBeSameAs(cfg);
        copy.FeedUrl.Should().Be("https://x");
        copy.SkippedVersion.Should().Be("1.2.3");
    }
}
