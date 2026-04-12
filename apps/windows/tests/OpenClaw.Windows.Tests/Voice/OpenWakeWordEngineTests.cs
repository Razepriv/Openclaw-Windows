using FluentAssertions;
using OpenClaw.Node.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class OpenWakeWordEngineTests
{
    [Fact]
    public void BuiltInKeywordMap_ContainsJarvis()
    {
        OpenWakeWordEngine.BuiltInKeywordMap.Should().ContainKey("jarvis");
        OpenWakeWordEngine.BuiltInKeywordMap["jarvis"].Should().Be("hey_jarvis");
    }

    [Fact]
    public void BuiltInKeywordMap_IsCaseInsensitive()
    {
        OpenWakeWordEngine.BuiltInKeywordMap.ContainsKey("JARVIS").Should().BeTrue();
        OpenWakeWordEngine.BuiltInKeywordMap.ContainsKey("Alexa").Should().BeTrue();
    }

    [Fact]
    public void SupportedBuiltInKeywords_HasFourEntries()
    {
        OpenWakeWordEngine.SupportedBuiltInKeywords.Count().Should().Be(4);
        OpenWakeWordEngine.SupportedBuiltInKeywords.Should().Contain(new[]
        {
            "jarvis", "alexa", "mycroft", "rhasspy",
        });
    }

    [Fact]
    public void FrameSamples_MatchesOpenWakeWordContract()
    {
        OpenWakeWordEngine.FrameSamples.Should().Be(1280);
    }

    [Fact]
    public void Create_UnknownKeyword_ThrowsWithHelpfulMessage()
    {
        Action act = () => OpenWakeWordEngine.Create(
            pythonPath: "python",
            scriptPath: "fake.py",
            keywords: new[] { "definitely-not-a-real-word" },
            threshold: 0.5);
        act.Should().Throw<ArgumentException>()
            .Which.Message.Should().Contain("Unknown OpenWakeWord keyword");
    }

    [Fact]
    public void Create_EmptyKeywordsList_Throws()
    {
        Action act = () => OpenWakeWordEngine.Create(
            pythonPath: "python",
            scriptPath: "fake.py",
            keywords: Array.Empty<string>(),
            threshold: 0.5);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Ctor_WithFakeBridge_ExposesKeywordsInOrder()
    {
        var bridge = new FakeWakeWordBridge();
        using var engine = new OpenWakeWordEngine(bridge, new[] { "jarvis", "alexa" });
        engine.Keywords.Should().BeEquivalentTo(new[] { "jarvis", "alexa" }, opts => opts.WithStrictOrdering());
        engine.FrameLength.Should().Be(OpenWakeWordEngine.FrameSamples);
    }

    [Fact]
    public void ProcessFrame_BuffersSmallFrames_Into1280SampleChunks()
    {
        var bridge = new FakeWakeWordBridge();
        using var engine = new OpenWakeWordEngine(bridge, new[] { "jarvis" });

        // Feed 5 x 256-sample frames = 1280 samples total. Only one 1280 frame should reach the bridge.
        for (int i = 0; i < 5; i++)
        {
            engine.ProcessFrame(new short[256]);
        }
        bridge.FramesSeen.Should().Be(1);

        // One more full 1280 should produce a second bridge frame.
        engine.ProcessFrame(new short[1280]);
        bridge.FramesSeen.Should().Be(2);
    }

    [Fact]
    public void ProcessFrame_ReturnsKeywordIndex_WhenBridgeDetects()
    {
        var bridge = new FakeWakeWordBridge();
        using var engine = new OpenWakeWordEngine(bridge, new[] { "jarvis", "alexa" });

        // Simulate a detection via the fake bridge
        bridge.Detect("alexa", 0.82);

        // Next ProcessFrame call returns the matching keyword index and clears pending.
        var idx = engine.ProcessFrame(new short[1280]);
        idx.Should().Be(1);

        // Subsequent call returns -1 (no new detection).
        var idx2 = engine.ProcessFrame(new short[1280]);
        idx2.Should().Be(-1);
    }

    [Fact]
    public void ProcessFrame_UnknownKeywordFromBridge_ReturnsMinusOne()
    {
        var bridge = new FakeWakeWordBridge();
        using var engine = new OpenWakeWordEngine(bridge, new[] { "jarvis" });

        bridge.Detect("rhasspy", 0.9);

        var idx = engine.ProcessFrame(new short[1280]);
        idx.Should().Be(-1);
    }

    [Fact]
    public void Dispose_UnsubscribesFromBridge()
    {
        var bridge = new FakeWakeWordBridge();
        var engine = new OpenWakeWordEngine(bridge, new[] { "jarvis" });
        engine.Dispose();
        bridge.DisposeCalled.Should().BeTrue();
    }

    [Fact]
    public void Ctor_NullBridge_Throws()
    {
        Action act = () => _ = new OpenWakeWordEngine(null!, new[] { "jarvis" });
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Ctor_EmptyKeywords_Throws()
    {
        var bridge = new FakeWakeWordBridge();
        Action act = () => _ = new OpenWakeWordEngine(bridge, Array.Empty<string>());
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// In-memory <see cref="IWakeWordBridge"/> that records every frame it
    /// sees and lets tests synthesize detections on demand.
    /// </summary>
    private sealed class FakeWakeWordBridge : IWakeWordBridge
    {
        public int FramesSeen { get; private set; }
        public bool DisposeCalled { get; private set; }

        public bool IsReady { get; private set; } = true;

        public event EventHandler? Ready;
        public event EventHandler<WakeWordDetection>? Detected;
        public event EventHandler<string>? Failed;

        public void Start() => Ready?.Invoke(this, EventArgs.Empty);

        public void SendFrame(short[] pcm16)
        {
            if (pcm16.Length != OpenWakeWordEngine.FrameSamples)
            {
                throw new ArgumentException(
                    $"Expected {OpenWakeWordEngine.FrameSamples}-sample frame, got {pcm16.Length}",
                    nameof(pcm16));
            }
            FramesSeen++;
        }

        public void Detect(string keyword, double confidence)
        {
            Detected?.Invoke(this, new WakeWordDetection { Keyword = keyword, Confidence = confidence });
        }

        public void SurfaceFailure(string msg) => Failed?.Invoke(this, msg);

        public ValueTask DisposeAsync()
        {
            DisposeCalled = true;
            return default;
        }
    }
}
