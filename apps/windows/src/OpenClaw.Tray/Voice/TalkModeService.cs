using System.IO;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Gateway;
using OpenClaw.Core.Voice;
using OpenClaw.Node.Voice;

namespace OpenClaw.Tray.Voice;

/// <summary>
/// Process-lifetime Phase 3 Talk Mode orchestrator. Runs alongside
/// <see cref="VoiceWakeService"/>, but only one of them owns the mic at a
/// time — <see cref="VoiceWakeService"/> stands down when
/// <see cref="TalkModeConfig.Enabled"/> is true.
///
/// When Talk Mode is enabled this service:
/// <list type="number">
///   <item>Loads the OpenWakeWord engine (same as Phase 2)</item>
///   <item>Opens the mic at <see cref="IWakeWordEngine.FrameLength"/> samples</item>
///   <item>Creates a <see cref="TalkModeController"/> that orchestrates the full
///         wake → capture → chat.send → chat event → talk.speak → playback loop</item>
///   <item>Hooks push-to-talk hotkey (shared code path with Phase 2)</item>
///   <item>Forwards <see cref="TalkModeSessionEvent"/>s to the overlay window</item>
/// </list>
/// Any error during construction leaves the controller null and logs the
/// error — the user sees it in the tray tooltip and can fix the config.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TalkModeService : IAsyncDisposable
{
    private readonly ConfigStore _configStore;
    private readonly ConfigWatcher _configWatcher;
    private readonly IChatSender _chatSender;
    private readonly IChatEventStream _chatEvents;
    private readonly ITalkSpeaker _talkSpeaker;
    private readonly IChimePlayer _chimes;
    private readonly VoiceWakeOverlayWindow _overlay;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<TalkModeService> _logger;

    private TalkModeController? _controller;
    private GlobalHotkeyPushToTalk? _hotkey;
    private VoiceWakeConfig _activeVoice = new();
    private TalkModeConfig _activeTalk = new();
    private bool _started;
    private int _disposed;

    public TalkModeService(
        ConfigStore configStore,
        ConfigWatcher configWatcher,
        IChatSender chatSender,
        IChatEventStream chatEvents,
        ITalkSpeaker talkSpeaker,
        IChimePlayer chimes,
        VoiceWakeOverlayWindow overlay,
        ILoggerFactory loggerFactory,
        ILogger<TalkModeService> logger)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _configWatcher = configWatcher ?? throw new ArgumentNullException(nameof(configWatcher));
        _chatSender = chatSender ?? throw new ArgumentNullException(nameof(chatSender));
        _chatEvents = chatEvents ?? throw new ArgumentNullException(nameof(chatEvents));
        _talkSpeaker = talkSpeaker ?? throw new ArgumentNullException(nameof(talkSpeaker));
        _chimes = chimes ?? throw new ArgumentNullException(nameof(chimes));
        _overlay = overlay ?? throw new ArgumentNullException(nameof(overlay));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsRunning => _controller is not null;

    public TalkModeConfig ActiveTalkConfig => _activeTalk;

    public Task StartAsync()
    {
        if (_started) return Task.CompletedTask;
        _started = true;
        _configWatcher.Changed += OnConfigChanged;
        var config = _configStore.Load();
        ApplyConfig(config.Node.Voice, config.Node.TalkMode);
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        if (!_started) return Task.CompletedTask;
        _configWatcher.Changed -= OnConfigChanged;
        TearDownController();
        _started = false;
        return Task.CompletedTask;
    }

    private void OnConfigChanged(object? sender, ConfigChangedEventArgs e)
    {
        ApplyConfig(e.Config.Node.Voice, e.Config.Node.TalkMode);
    }

    private void ApplyConfig(VoiceWakeConfig voice, TalkModeConfig talk)
    {
        voice.Normalize();
        talk.Normalize();

        // Phase 3 only activates when BOTH the Voice Wake switch and the
        // Talk Mode switch are on. Otherwise we stand down so Phase 2's
        // VoiceWakeService can own the mic (or neither service does).
        if (!voice.Enabled || !talk.Enabled)
        {
            if (_controller is not null)
            {
                _logger.LogInformation(
                    "Talk Mode controller stopping (voiceEnabled={Voice}, talkEnabled={Talk})",
                    voice.Enabled, talk.Enabled);
            }
            TearDownController();
            _activeVoice = voice;
            _activeTalk = talk;
            return;
        }

        bool needsRestart = _controller is null || HasMaterialChange(_activeVoice, voice, _activeTalk, talk);
        _activeVoice = voice;
        _activeTalk = talk;
        if (!needsRestart) return;

        TearDownController();
        try
        {
            var scriptPath = Path.Combine(AppContext.BaseDirectory, VoiceWakeService.BridgeScriptRelativePath);
            var engine = OpenWakeWordEngine.Create(
                pythonPath: voice.PythonPath,
                scriptPath: scriptPath,
                keywords: voice.TriggerWords,
                threshold: voice.DetectionThreshold,
                loggerFactory: _loggerFactory);
            var mic = new NAudioMicCapture(
                voice.MicDeviceId,
                engine.FrameLength,
                _loggerFactory.CreateLogger<NAudioMicCapture>());
            var recognizer = new WindowsSpeechRecognizer(_loggerFactory.CreateLogger<WindowsSpeechRecognizer>());
            var player = new NAudioTtsPlayer(_loggerFactory.CreateLogger<NAudioTtsPlayer>());

            _controller = new TalkModeController(
                engine, mic, recognizer,
                _chatSender, _chatEvents, _talkSpeaker, player,
                talk, voice,
                _loggerFactory.CreateLogger<TalkModeController>());
            _controller.SessionEvent += OnSessionEvent;
            _ = _controller.StartAsync();
            _logger.LogInformation("Talk Mode controller started");

            if (voice.PushToTalkEnabled)
            {
                _hotkey = new GlobalHotkeyPushToTalk(voice.PushToTalkHotkey);
                _hotkey.PressStarted += (_, _) => _controller?.BeginPushToTalk();
                _hotkey.PressEnded += (_, _) => _controller?.EndPushToTalk();
                try
                {
                    _hotkey.Start();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Push-to-talk hotkey registration failed for '{Chord}'", voice.PushToTalkHotkey);
                    _hotkey.Dispose();
                    _hotkey = null;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start Talk Mode controller");
            TearDownController();
        }
    }

    private static bool HasMaterialChange(
        VoiceWakeConfig oldVoice, VoiceWakeConfig newVoice,
        TalkModeConfig oldTalk, TalkModeConfig newTalk)
    {
        if (oldVoice.PythonPath != newVoice.PythonPath) return true;
        if (Math.Abs(oldVoice.DetectionThreshold - newVoice.DetectionThreshold) > 1e-6) return true;
        if (!oldVoice.TriggerWords.SequenceEqual(newVoice.TriggerWords)) return true;
        if (oldVoice.MicDeviceId != newVoice.MicDeviceId) return true;
        if (oldVoice.Locale != newVoice.Locale) return true;
        if (oldVoice.PushToTalkEnabled != newVoice.PushToTalkEnabled) return true;
        if (oldVoice.PushToTalkHotkey != newVoice.PushToTalkHotkey) return true;
        if (oldTalk.VoiceId != newTalk.VoiceId) return true;
        if (oldTalk.ModelId != newTalk.ModelId) return true;
        if (oldTalk.Language != newTalk.Language) return true;
        if (oldTalk.Speed != newTalk.Speed) return true;
        if (oldTalk.ContinueAfterReply != newTalk.ContinueAfterReply) return true;
        if (oldTalk.MaxTurnsPerSession != newTalk.MaxTurnsPerSession) return true;
        if (Math.Abs(oldTalk.BargeInRmsThreshold - newTalk.BargeInRmsThreshold) > 1e-6) return true;
        if (oldTalk.BargeInSustainMs != newTalk.BargeInSustainMs) return true;
        return false;
    }

    private void OnSessionEvent(object? sender, TalkModeSessionEvent evt)
    {
        _overlay.ApplyTalkModeEvent(evt);
        if (evt.Kind == TalkModeSessionEventKind.WakeTriggered ||
            evt.Kind == TalkModeSessionEventKind.PushToTalkStarted)
        {
            _chimes.Play(_activeVoice.TriggerChime);
        }
        else if (evt.Kind == TalkModeSessionEventKind.SpeakingStarted)
        {
            _chimes.Play(_activeVoice.SendChime);
        }
    }

    private void TearDownController()
    {
        if (_hotkey is not null)
        {
            try { _hotkey.Dispose(); } catch { }
            _hotkey = null;
        }
        if (_controller is not null)
        {
            _controller.SessionEvent -= OnSessionEvent;
            try { _controller.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2)); } catch { }
            _controller = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await StopAsync();
    }
}
