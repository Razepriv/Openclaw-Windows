using FluentAssertions;
using OpenClaw.Core.Canvas;
using OpenClaw.Core.Config;

namespace OpenClaw.Windows.Tests.Phase4;

public sealed class CanvasConfigTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _tempPath;

    public CanvasConfigTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-canvas-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _tempPath = Path.Combine(_tempDir, "openclaw.json");
    }

    [Fact]
    public void Defaults_AreReasonable()
    {
        var config = new CanvasConfig();
        config.Enabled.Should().BeTrue();
        config.Width.Should().Be(1280);
        config.Height.Should().Be(800);
        config.Topmost.Should().BeFalse();
        config.AllowedUrlPatterns.Should().BeEmpty();
        config.HomeUrl.Should().BeNull();
    }

    [Fact]
    public void Normalize_ClampsWidthAndHeight()
    {
        var tiny = new CanvasConfig { Width = 10, Height = 10 };
        tiny.Normalize();
        tiny.Width.Should().BeGreaterThanOrEqualTo(320);
        tiny.Height.Should().BeGreaterThanOrEqualTo(240);

        var huge = new CanvasConfig { Width = 99_999, Height = 99_999 };
        huge.Normalize();
        huge.Width.Should().BeLessThanOrEqualTo(7680);
        huge.Height.Should().BeLessThanOrEqualTo(4320);
    }

    [Fact]
    public void IsUrlAllowed_EmptyAllowList_AllowsAll()
    {
        var config = new CanvasConfig();
        config.IsUrlAllowed(new Uri("https://anything.example/page")).Should().BeTrue();
    }

    [Fact]
    public void IsUrlAllowed_ExactHostMatch()
    {
        var config = new CanvasConfig { AllowedUrlPatterns = new() { "trusted.example" } };
        config.IsUrlAllowed(new Uri("https://trusted.example/page")).Should().BeTrue();
        config.IsUrlAllowed(new Uri("https://bad.example/page")).Should().BeFalse();
    }

    [Fact]
    public void IsUrlAllowed_WildcardSubdomain()
    {
        var config = new CanvasConfig { AllowedUrlPatterns = new() { "*.example.com" } };
        config.IsUrlAllowed(new Uri("https://a.example.com/")).Should().BeTrue();
        config.IsUrlAllowed(new Uri("https://b.example.com/")).Should().BeTrue();
        config.IsUrlAllowed(new Uri("https://example.com/")).Should().BeFalse();
        config.IsUrlAllowed(new Uri("https://evil.com/")).Should().BeFalse();
    }

    [Fact]
    public void IsUrlAllowed_SchemeOnlyPattern()
    {
        var config = new CanvasConfig { AllowedUrlPatterns = new() { "https:" } };
        config.IsUrlAllowed(new Uri("https://anywhere.test/")).Should().BeTrue();
        config.IsUrlAllowed(new Uri("http://anywhere.test/")).Should().BeFalse();
    }

    [Fact]
    public void RoundTrip_ThroughConfigStore_PreservesFields()
    {
        var store = new ConfigStore(_tempPath);
        var original = new OpenClawConfig();
        original.Node.Canvas.Enabled = false;
        original.Node.Canvas.Width = 640;
        original.Node.Canvas.Height = 480;
        original.Node.Canvas.Topmost = true;
        original.Node.Canvas.HomeUrl = "https://home.example/";
        original.Node.Canvas.AllowedUrlPatterns = new List<string> { "*.example.com", "https:" };
        store.Save(original);

        var reloaded = store.Load();
        var canvas = reloaded.Node.Canvas;
        canvas.Enabled.Should().BeFalse();
        canvas.Width.Should().Be(640);
        canvas.Height.Should().Be(480);
        canvas.Topmost.Should().BeTrue();
        canvas.HomeUrl.Should().Be("https://home.example/");
        canvas.AllowedUrlPatterns.Should().BeEquivalentTo(new[] { "*.example.com", "https:" });
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}

public sealed class CanvasCommandsTests
{
    [Fact]
    public void AllCommands_AreCanonicalStrings()
    {
        CanvasCommands.Present.Should().Be("canvas.present");
        CanvasCommands.Hide.Should().Be("canvas.hide");
        CanvasCommands.Navigate.Should().Be("canvas.navigate");
        CanvasCommands.Eval.Should().Be("canvas.eval");
        CanvasCommands.Snapshot.Should().Be("canvas.snapshot");
    }

    [Fact]
    public void All_IncludesEveryCommand()
    {
        CanvasCommands.All.Should().HaveCount(5);
        CanvasCommands.All.Should().Contain(new[]
        {
            CanvasCommands.Present,
            CanvasCommands.Hide,
            CanvasCommands.Navigate,
            CanvasCommands.Eval,
            CanvasCommands.Snapshot,
        });
    }
}
