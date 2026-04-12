using System.IO;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Gateway;
using OpenClaw.Core.Voice;
using OpenClaw.Node.Voice;
using OpenClaw.Tray.Services;

namespace OpenClaw.Tray.Voice;

/// <summary>
/// Process-lifetime Voice Wake orchestrator. Watches the config, boots the
/// <see cref="VoiceWakeCoordinator"/> when Voice Wake is enabled, forwards
/// session events into the overlay window and the chime player, and tears
/// everything down on config changes or app shutdown.
///
/// The wake-word engine is <see cref="OpenWakeWordEngine"/>, which launches a
/// Python subprocess running <c>scripts/openclaw-wakeword.py</c>. If Python
/// or the <c>openwakeword</c> package is missing, engine construction throws
/// and voice remains off — the tray tooltip surfaces the error, same UX as
/// the earlier "missing access key" path.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VoiceWakeService : IAsyncDisposable
{
    /// <summary>
    /// Relative path of the bundled Python bridge script. The OpenClaw.Tray
    /// csproj ships this file as Content next to <c>OpenClaw.exe</c> at build
    /// time so the runtime resolution is just <c>AppContext.BaseDirectory</c>
    /// + <see cref="BridgeScriptRelativePath"/>.
    /// </summary>
    public const string BridgeScriptRelativePath = "scripts/openclaw-wakeword.py";

    private readonly ConfigStore _configStore;
    private readonly ConfigWatcher _configWatcher;
    private readonly IAgentSender _agentSender;
    private readonly IChimePlayer _chimes;
    private readonly VoiceWakeOverlayWindow _overlay;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<VoiceWakeService> _logger;

    private VoiceWakeCoordinator? _coordinator;
    private GlobalHotkeyPushToTalk? _hotkey;
    private VoiceWakeConfig _activeConfig = new();
    private bool _started;
    private int _disposed;

    public VoiceWakeService(
        ConfigStore configStore,
        ConfigWatcher configWatcher,
        IAgentSender agentSender,
        IChimePlayer chimes,
        VoiceWakeOverlayWindow overlay,
        ILoggerFactory loggerFactory,
        ILogger<VoiceWakeService> logger)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _configWatcher = configWatcher ?? throw new ArgumentNullException(nameof(configWatcher));
        _agentSender = agentSender ?? throw new ArgumentNullException(nameof(agentSender));
        _chimes = chimes ?? throw new ArgumentNullException(nameof(chimes));
        _overlay = overlay ?? throw new ArgumentNullException(nameof(overlay));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsRunning => _coordinator is not null;

    public VoiceWakeConfig ActiveConfig => _activeConfig;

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
        TearDownCoordinator();
        _started = false;
        return Task.CompletedTask;
    }

    private void OnConfigChanged(object? sender, ConfigChangedEventArgs e)
    {
        ApplyConfig(e.Config.Node.Voice, e.Config.Node.TalkMode);
    }

    private void ApplyConfig(VoiceWakeConfig newConfig, TalkModeConfig talkMode)
    {
        newConfig.Normalize();
        talkMode.Normalize();

        // When Talk Mode is enabled, the Phase 3 TalkModeService owns the mic
        // pipeline — we must stand down to avoid double-opening the capture
        // device and fighting over the wake engine.
        if (!newConfig.Enabled || talkMode.Enabled)
        {
            if (_coordinator is not null)
            {
                _logger.LogInformation(
                    "Voice Wake coordinator stopping (enabled={Enabled}, talkMode={TalkMode})",
                    newConfig.Enabled, talkMode.Enabled);
            }
            TearDownCoordinator();
            _activeConfig = newConfig;
            return;
        }

        bool needsRestart = _coordinator is null || HasMaterialChange(_activeConfig, newConfig);
        _activeConfig = newConfig;
        if (!needsRestart) return;

        TearDownCoordinator();
        try
        {
            var scriptPath = Path.Combine(AppContext.BaseDirectory, BridgeScriptRelativePath);
            var engine = OpenWakeWordEngine.Create(
                pythonPath: newConfig.PythonPath,
                scriptPath: scriptPath,
                keywords: newConfig.TriggerWords,
                threshold: newConfig.DetectionThreshold,
                loggerFactory: _loggerFactory);
            var mic = new NAudioMicCapture(
                newConfig.MicDeviceId,
                engine.FrameLength,
                _loggerFactory.CreateLogger<NAudioMicCapture>());
            var recognizer = new WindowsSpeechRecognizer(_loggerFactory.CreateLogger<WindowsSpeechRecognizer>());
            _coordinator = new VoiceWakeCoordinator(
                engine, mic, recognizer, _agentSender, newConfig,
                _loggerFactory.CreateLogger<VoiceWakeCoordinator>());
            _coordinator.SessionEvent += OnSessionEvent;
            _ = _coordinator.StartAsync();
            _logger.LogInformation("Voice Wake coordinator started");

            if (newConfig.PushToTalkEnabled)
            {
                _hotkey = new GlobalHotkeyPushToTalk(newConfig.PushToTalkHotkey);
                _hotkey.PressStarted += (_, _) => _coordinator?.BeginPushToTalk();
                _hotkey.PressEnded += (_, _) => _coordinator?.EndPushToTalk();
                try
                {
                    _hotkey.Start();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Push-to-talk hotkey registration failed for '{Chord}'", newConfig.PushToTalkHotkey);
                    _hotkey.Dispose();
                    _hotkey = null;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start Voice Wake coordinator");
            TearDownCoordinator();
        }
    }

    private static bool HasMaterialChange(VoiceWakeConfig oldC, VoiceWakeConfig newC)
    {
        if (oldC.PythonPath != newC.PythonPath) return true;
        if (Math.Abs(oldC.DetectionThreshold - newC.DetectionThreshold) > 1e-6) return true;
        if (!oldC.TriggerWords.SequenceEqual(newC.TriggerWords)) return true;
        if (oldC.MicDeviceId != newC.MicDeviceId) return true;
        if (oldC.Locale != newC.Locale) return true;
        if (oldC.PushToTalkEnabled != newC.PushToTalkEnabled) return true;
        if (oldC.PushToTalkHotkey != newC.PushToTalkHotkey) return true;
        return false;
    }

    private void OnSessionEvent(object? sender, VoiceWakeSessionEvent evt)
    {
        _overlay.ApplySessionEvent(evt);
        if (evt.Kind == VoiceWakeSessionEventKind.WakeTriggered)
        {
            _chimes.Play(_activeConfig.TriggerChime);
        }
        else if (evt.Kind == VoiceWakeSessionEventKind.SendRequested)
        {
            _chimes.Play(_activeConfig.SendChime);
        }
    }

    private void TearDownCoordinator()
    {
        if (_hotkey is not null)
        {
            try { _hotkey.Dispose(); } catch { }
            _hotkey = null;
        }
        if (_coordinator is not null)
        {
            _coordinator.SessionEvent -= OnSessionEvent;
            try { _coordinator.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2)); } catch { }
            _coordinator = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await StopAsync();
    }
}
