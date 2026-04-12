using FluentAssertions;
using OpenClaw.Core.Config;
using OpenClaw.Core.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class VoiceWakeConfigTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _tempPath;

    public VoiceWakeConfigTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-voicecfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _tempPath = Path.Combine(_tempDir, "openclaw.json");
    }

    [Fact]
    public void Defaults_AreSafeForFreshInstall()
    {
        var config = new VoiceWakeConfig();
        config.Enabled.Should().BeFalse("Voice Wake must be opt-in so fresh installs never touch the mic");
        config.PythonPath.Should().Be("python");
        config.DetectionThreshold.Should().Be(0.5);
        config.TriggerWords.Should().ContainSingle().Which.Should().Be("jarvis");
        config.Locale.Should().Be("en-US");
        config.Sensitivity.Should().Be(0.5);
        config.SilenceWindowSeconds.Should().Be(2.0);
        config.TriggerOnlySilenceSeconds.Should().Be(5.0);
        config.CaptureHardStopSeconds.Should().Be(120.0);
    }

    [Fact]
    public void Normalize_ClampsOutOfRangeSensitivity()
    {
        var low = new VoiceWakeConfig { Sensitivity = -1.0 };
        low.Normalize();
        low.Sensitivity.Should().Be(0.0);

        var high = new VoiceWakeConfig { Sensitivity = 3.7 };
        high.Normalize();
        high.Sensitivity.Should().Be(1.0);
    }

    [Fact]
    public void Normalize_ClampsOutOfRangeDetectionThreshold()
    {
        var low = new VoiceWakeConfig { DetectionThreshold = -0.5 };
        low.Normalize();
        low.DetectionThreshold.Should().Be(0.0);

        var high = new VoiceWakeConfig { DetectionThreshold = 9.0 };
        high.Normalize();
        high.DetectionThreshold.Should().Be(1.0);
    }

    [Fact]
    public void Normalize_RestoresSaneTimeouts()
    {
        var bad = new VoiceWakeConfig
        {
            SilenceWindowSeconds = 0,
            TriggerOnlySilenceSeconds = -1,
            CaptureHardStopSeconds = 0,
        };
        bad.Normalize();
        bad.SilenceWindowSeconds.Should().BePositive();
        bad.TriggerOnlySilenceSeconds.Should().BePositive();
        bad.CaptureHardStopSeconds.Should().BePositive();
    }

    [Fact]
    public void Normalize_EmptyTriggerWords_GetsDefaultJarvis()
    {
        var config = new VoiceWakeConfig { TriggerWords = new List<string>() };
        config.Normalize();
        config.TriggerWords.Should().ContainSingle().Which.Should().Be("jarvis");
    }

    [Fact]
    public void Normalize_EmptyLocale_GetsEnUS()
    {
        var config = new VoiceWakeConfig { Locale = "   " };
        config.Normalize();
        config.Locale.Should().Be("en-US");
    }

    [Fact]
    public void Normalize_EmptyPythonPath_GetsPython()
    {
        var config = new VoiceWakeConfig { PythonPath = "  " };
        config.Normalize();
        config.PythonPath.Should().Be("python");
    }

    [Fact]
    public void RoundTrip_ThroughConfigStore_PreservesEveryField()
    {
        var store = new ConfigStore(_tempPath);
        var original = new OpenClawConfig();
        original.Node.Voice.Enabled = true;
        original.Node.Voice.PythonPath = @"C:\dev\venvs\owwenv\Scripts\python.exe";
        original.Node.Voice.DetectionThreshold = 0.65;
        original.Node.Voice.TriggerWords = new List<string> { "jarvis", "alexa" };
        original.Node.Voice.MicDeviceId = "mic-abc";
        original.Node.Voice.Locale = "en-GB";
        original.Node.Voice.Sensitivity = 0.7;
        original.Node.Voice.TriggerChime = VoiceWakeChime.Classic;
        original.Node.Voice.SendChime = VoiceWakeChime.Subtle;
        original.Node.Voice.PushToTalkHotkey = "LCtrl+Space";
        original.Node.Voice.PushToTalkEnabled = false;
        original.Node.Voice.TriggersTalkMode = true;
        original.Node.Voice.SilenceWindowSeconds = 3.5;
        original.Node.Voice.TriggerOnlySilenceSeconds = 7.0;
        original.Node.Voice.CaptureHardStopSeconds = 60;

        store.Save(original);
        var reloaded = store.Load();

        reloaded.Node.Voice.Enabled.Should().BeTrue();
        reloaded.Node.Voice.PythonPath.Should().Be(@"C:\dev\venvs\owwenv\Scripts\python.exe");
        reloaded.Node.Voice.DetectionThreshold.Should().Be(0.65);
        reloaded.Node.Voice.TriggerWords.Should().BeEquivalentTo(new[] { "jarvis", "alexa" });
        reloaded.Node.Voice.MicDeviceId.Should().Be("mic-abc");
        reloaded.Node.Voice.Locale.Should().Be("en-GB");
        reloaded.Node.Voice.Sensitivity.Should().Be(0.7);
        reloaded.Node.Voice.TriggerChime.Should().Be(VoiceWakeChime.Classic);
        reloaded.Node.Voice.SendChime.Should().Be(VoiceWakeChime.Subtle);
        reloaded.Node.Voice.PushToTalkHotkey.Should().Be("LCtrl+Space");
        reloaded.Node.Voice.PushToTalkEnabled.Should().BeFalse();
        reloaded.Node.Voice.TriggersTalkMode.Should().BeTrue();
        reloaded.Node.Voice.SilenceWindowSeconds.Should().Be(3.5);
        reloaded.Node.Voice.TriggerOnlySilenceSeconds.Should().Be(7.0);
        reloaded.Node.Voice.CaptureHardStopSeconds.Should().Be(60);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
