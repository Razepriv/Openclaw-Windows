using FluentAssertions;
using OpenClaw.Core.Config;
using OpenClaw.Core.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class TalkModeConfigTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _tempPath;

    public TalkModeConfigTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-talkcfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _tempPath = Path.Combine(_tempDir, "openclaw.json");
    }

    [Fact]
    public void Defaults_AreSafeForFreshInstall()
    {
        var config = new TalkModeConfig();
        config.Enabled.Should().BeFalse();
        config.VoiceId.Should().BeNull();
        config.ContinueAfterReply.Should().BeTrue();
        config.MaxTurnsPerSession.Should().Be(10);
        config.BargeInRmsThreshold.Should().Be(0.08);
        config.BargeInSustainMs.Should().Be(400);
        config.ReplyTimeoutSeconds.Should().Be(45);
    }

    [Fact]
    public void Normalize_ClampsBargeInRmsThreshold()
    {
        var low = new TalkModeConfig { BargeInRmsThreshold = -1 };
        low.Normalize();
        low.BargeInRmsThreshold.Should().Be(0);

        var high = new TalkModeConfig { BargeInRmsThreshold = 2 };
        high.Normalize();
        high.BargeInRmsThreshold.Should().Be(1);
    }

    [Fact]
    public void Normalize_ClampsSustainWindow()
    {
        var tiny = new TalkModeConfig { BargeInSustainMs = 5 };
        tiny.Normalize();
        tiny.BargeInSustainMs.Should().Be(50);

        var huge = new TalkModeConfig { BargeInSustainMs = 999_999 };
        huge.Normalize();
        huge.BargeInSustainMs.Should().Be(5_000);
    }

    [Fact]
    public void Normalize_ClampsMaxTurnsAndTimeouts()
    {
        var zero = new TalkModeConfig { MaxTurnsPerSession = 0, ReplyTimeoutSeconds = 1 };
        zero.Normalize();
        zero.MaxTurnsPerSession.Should().Be(1);
        zero.ReplyTimeoutSeconds.Should().Be(5);

        var huge = new TalkModeConfig { MaxTurnsPerSession = 1_000, ReplyTimeoutSeconds = 1_000 };
        huge.Normalize();
        huge.MaxTurnsPerSession.Should().Be(100);
        huge.ReplyTimeoutSeconds.Should().Be(300);
    }

    [Fact]
    public void Normalize_ClampsSpeed()
    {
        var slow = new TalkModeConfig { Speed = 0.1 };
        slow.Normalize();
        slow.Speed.Should().Be(0.5);

        var fast = new TalkModeConfig { Speed = 3.0 };
        fast.Normalize();
        fast.Speed.Should().Be(2.0);
    }

    [Fact]
    public void RoundTrip_ThroughConfigStore_PreservesEveryField()
    {
        var store = new ConfigStore(_tempPath);
        var original = new OpenClawConfig();
        original.Node.TalkMode.Enabled = true;
        original.Node.TalkMode.VoiceId = "rachel";
        original.Node.TalkMode.ModelId = "eleven_turbo_v2_5";
        original.Node.TalkMode.Language = "en";
        original.Node.TalkMode.Speed = 1.1;
        original.Node.TalkMode.ContinueAfterReply = false;
        original.Node.TalkMode.MaxTurnsPerSession = 4;
        original.Node.TalkMode.BargeInRmsThreshold = 0.12;
        original.Node.TalkMode.BargeInSustainMs = 300;
        original.Node.TalkMode.InterTurnSilenceSeconds = 8.0;
        original.Node.TalkMode.ReplyTimeoutSeconds = 60;

        store.Save(original);
        var reloaded = store.Load();

        var talk = reloaded.Node.TalkMode;
        talk.Enabled.Should().BeTrue();
        talk.VoiceId.Should().Be("rachel");
        talk.ModelId.Should().Be("eleven_turbo_v2_5");
        talk.Language.Should().Be("en");
        talk.Speed.Should().Be(1.1);
        talk.ContinueAfterReply.Should().BeFalse();
        talk.MaxTurnsPerSession.Should().Be(4);
        talk.BargeInRmsThreshold.Should().Be(0.12);
        talk.BargeInSustainMs.Should().Be(300);
        talk.InterTurnSilenceSeconds.Should().Be(8.0);
        talk.ReplyTimeoutSeconds.Should().Be(60);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
