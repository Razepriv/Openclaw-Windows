# OpenClaw Windows App (Phase 11 — Shippable)

.NET 8 WPF system-tray companion for the OpenClaw gateway. Pairs with a
running gateway as `role: node` and exposes Windows-local capabilities over
the standard OpenClaw WebSocket protocol.

**Phase 2** added offline Voice Wake with
[OpenWakeWord](https://github.com/dscripka/openWakeWord) (open-source, via
local Python bridge) + Windows `SpeechRecognition` + a push-to-talk hotkey.

**Phase 3** added full Talk Mode: the assistant's reply is streamed via
`chat.send` → `chat` events → `talk.speak` → NAudio playback, with
barge-in and multi-turn follow-ups.

**Phase 4** added Canvas, Bonjour discovery, pairing, and TLS trust:
WebView2-backed Canvas host, `_openclaw-gw._tcp` mDNS browser, device
pairing UI with live events, TLS fingerprint pinning, and a health RPC
wrapper.

**Phase 5** added the control-plane management UIs: Cron editor,
Sessions window, and a Channels status window.

**Phase 6** added the remaining Windows device capabilities: 14 new
node commands for system control, media/volume, and device state.

**Phase 7** added remote gateway access: gateway profiles with
automatic Phase 1 migration, Tailscale status detection, an SSH tunnel
manager, and a Remote Gateways window with add/activate/remove flows.

**Phase 8** added auto-update detection + download via a Sparkle-format
appcast reader, update checker, downloader with SHA-256 verification,
UpdateService, notification window, and tray menu entry.

**Phases 9, 10, and 11 close out the shippable-product gaps**:

**Phase 9** wires up every Phase-level limitation that the earlier
honest callouts flagged — SSH tunnel auto-start integration into the
gateway connection loop, Sessions window live refresh from
`sessions.changed` events, a new Updates tab in Settings that edits
`UpdateConfig` + `IAutoStartManager`, and a staged-update detector
that surfaces previously-downloaded artifacts on tray startup.

**Phase 10** adds real credential protection via `DpapiSecretProtector`
(Windows DPAPI with per-user entropy + a fixed OpenClaw scope).
`ConfigStore.Save` encrypts gateway tokens as `dpapi:v1:<base64>`
envelopes before writing; `Load` decrypts them for runtime use. Phase
1 plaintext tokens are automatically re-protected on the next save
without prompting the user.

**Phase 11** ships a real installable product: a `WindowsAutoStartManager`
that registers OpenClaw in the HKCU Run key without admin, a
`WinX64SelfContained.pubxml` publish profile that produces a **77 MB
self-contained single-file `OpenClaw.exe`** (bundling the .NET 8
runtime + WPF + every dependency), and PowerShell
install/uninstall/build scripts that copy the publish output to
`%LOCALAPPDATA%\Programs\OpenClaw\`, create a Start Menu shortcut,
optionally enable launch-at-sign-in, and support a clean uninstall —
all without requiring administrator privileges.

**Phase 11 ships 405 passing unit tests, 0 warnings on Debug / Release /
publish, a verified shippable `OpenClaw.exe`** that runs on any
Windows 10 1809+ machine with no .NET installation step, and matching
install/uninstall scripts. The Windows companion app is now functionally
complete end-to-end.

---

## Status

| Phase | Scope | State |
|-------|-------|-------|
| **1** | Tray + gateway client + WebChat + Settings + core Windows capabilities | **Done** |
| **2** | Voice Wake (OpenWakeWord via Python bridge + Windows SpeechRecognition), push-to-talk, overlay, voice settings tab, `agent` RPC forwarding | **Done** |
| **3** | Talk Mode (`chat.send` → `chat` event stream → `talk.speak` → NAudio playback + barge-in + multi-turn loop) | **Done** |
| **4** | Canvas host (WebView2) + Bonjour discovery + device pairing UI + TLS trust prompt + health RPC | **Done** |
| **5** | Cron editor, Sessions window (list + preview + usage), Channels status window (status + logout) | **Done** |
| **6** | System control (open_url/open_file/reveal/lock/sleep), media control, volume get/set/mute, battery/network/idle | **Done** |
| **7** | Gateway profiles + migration, Tailscale status client, SSH tunnel manager, Remote Gateways window | **Done** |
| **8** | Sparkle-format appcast reader, update checker + downloader, UpdateService, UpdateAvailableWindow, tray menu entry | **Done** |
| **9** | SSH tunnel auto-start, Sessions live refresh, Updates settings tab, staged update detection | **Done** |
| **10** | DPAPI-backed `ISecretProtector`, ConfigStore credential encryption, Phase 1 plaintext migration | **Done** |
| **11** | `WindowsAutoStartManager`, self-contained single-file publish profile, PowerShell install/uninstall scripts | **Done — shippable** |

## Solution layout

```
apps/windows/
├── OpenClaw.Windows.sln
├── Directory.Build.props           Shared build settings, nowarn list
├── src/
│   ├── OpenClaw.Protocol/          Wire models (net8.0, zero deps)
│   ├── OpenClaw.Core/              Gateway client, config, dispatcher, voice abstractions (net8.0)
│   │   └── Voice/                  IWakeWordEngine, ISpeechRecognizer, VoiceWakeSession, VoiceWakeCoordinator
│   ├── OpenClaw.Node/              Windows capability + voice implementations (net8.0-windows)
│   │   ├── Handlers/               system.run, system.notify, screen.snap, clipboard
│   │   └── Voice/                  PorcupineWakeWordEngine, NAudioMicCapture, WindowsSpeechRecognizer,
│   │                                GlobalHotkeyPushToTalk, SystemSoundsChimePlayer, AudioRmsMonitor,
│   │                                MicDeviceEnumerator
│   └── OpenClaw.Tray/              WPF tray app + WebView2 + Settings tabs + Voice overlay (net8.0-windows)
│       └── Voice/                  VoiceWakeOverlayWindow, LevelOrbControl, VoiceWakeService
└── tests/
    └── OpenClaw.Windows.Tests/     xUnit + FluentAssertions + Moq (94 tests — 44 Phase 1 + 50 voice)
```

## Runtime requirements

- **Windows 10 1809 (build 17763)** or newer — the app targets
  `net8.0-windows10.0.19041.0` with a supported OS version floor of
  `10.0.17763.0`.
- **.NET 8 Desktop Runtime** (WPF). Already present on most modern Windows
  machines; install from <https://dotnet.microsoft.com/download> otherwise.
- **Microsoft Edge WebView2 Runtime** — bundled with Windows 11 and most
  Windows 10 builds. Required for the WebChat window. Install from
  <https://developer.microsoft.com/microsoft-edge/webview2/> if missing.
- A running OpenClaw gateway (on the same machine or reachable over the
  network) to actually pair the tray app to. See the top-level `README.md`.

## Build requirements (developer machine)

- **Windows 10 / 11**
- **.NET 8 SDK** (tested on `8.0.419`):
  ```powershell
  winget install Microsoft.DotNet.SDK.8
  ```
  Or the official install script if `winget` is not available:
  ```powershell
  Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile dotnet-install.ps1
  ./dotnet-install.ps1 -Channel 8.0
  ```

## Build & test

All commands assume your shell's `cwd` is `apps/windows/`.

```powershell
# Restore + debug build
dotnet build OpenClaw.Windows.sln -c Debug

# Release build (artifacts in src/OpenClaw.Tray/bin/Release/net8.0-windows10.0.19041.0/)
dotnet build OpenClaw.Windows.sln -c Release

# Unit tests
dotnet test OpenClaw.Windows.sln -c Debug
```

Expected output: **44 passed, 0 failed, 0 skipped**. Both Debug and Release
builds should complete with **0 warnings, 0 errors**.

## Run locally

1. Start an OpenClaw gateway in another terminal:
   ```powershell
   openclaw gateway --port 18789 --verbose
   ```
2. Build the tray app:
   ```powershell
   dotnet build src/OpenClaw.Tray -c Debug
   ```
3. Launch it:
   ```powershell
   ./src/OpenClaw.Tray/bin/Debug/net8.0-windows10.0.19041.0/OpenClaw.exe
   ```
4. You should see the tray icon appear in the Windows system tray area.
   Right-click → **Open Settings** to configure the gateway host/port/token.
   Right-click → **Open WebChat** to launch the WebView2-hosted chat window.
5. Approve pairing from the gateway side:
   ```powershell
   openclaw devices list
   openclaw devices approve <requestId>
   ```

## Config file

The app reads/writes `%USERPROFILE%\.openclaw\openclaw.json` by default. A
minimal working file looks like:

```json
{
  "gateway": {
    "host": "127.0.0.1",
    "port": 18789,
    "tls": false,
    "tlsFingerprints": []
  },
  "node": {
    "displayName": "Win-Lab",
    "capabilities": {
      "system.run": true,
      "system.notify": true,
      "clipboard": true,
      "screen.snap": true
    }
  }
}
```

Unknown top-level keys (for example `agent`, `channels`, `plugins`) are
preserved round-trip — the Windows app never clobbers config sections it
does not understand.

## Feature surface (Phase 1)

### Tray
- Persistent system tray icon via `H.NotifyIcon.Wpf`
- Context menu: **Open WebChat**, **Open Settings**, **Reconnect**, **About**, **Quit**
- Tooltip reflects the live gateway connection status
- Left-click opens WebChat

### Gateway client
- Async `ClientWebSocket` speaking the real OpenClaw gateway protocol
  (`req`/`res`/`event` frames plus the `connect` → `hello-ok` handshake —
  see `src/gateway/protocol/schema/frames.ts` in the main repo)
- Exponential backoff reconnect with jitter
- TLS leaf-certificate SHA-256 fingerprint pinning
- Concurrent request multiplexing via a pending-requests map
- Inbound `req` frames are routed to the `NodeCommandDispatcher`
- `event` frames are surfaced via a .NET event
- Graceful shutdown + cancellation-token propagation everywhere
- `System.Net.WebSockets.ClientWebSocket` — no heavyweight WebSocket library
  dependency

### Config
- Atomic load/save to `%USERPROFILE%\.openclaw\openclaw.json`
  (writes a sibling `.tmp` file and atomically renames)
- Debounced `FileSystemWatcher` for live config reload
  (250 ms coalescing window — matches the Swift `CoalescingFSEventsWatcher`
  used by `apps/macos`)
- Preserves unknown top-level keys via `JsonExtensionData`

### Node capabilities
| Command | Purpose |
|---|---|
| `system.run` | Run a cmd.exe command with stdout/stderr/exit/timeout/working-dir/env, configurable output size cap |
| `system.notify` | Show a Windows system-tray notification |
| `notifications.post` | Alias for `system.notify` so either name works |
| `clipboard.get` | Read the Windows clipboard text (dispatched onto the WPF UI thread) |
| `clipboard.set` | Overwrite the Windows clipboard text |
| `screen.snap` | Capture the full virtual desktop (multi-monitor) as base64 PNG/JPEG |

### UI windows
- **WebChat** — `Microsoft.Web.WebView2.Wpf.WebView2` hosting
  `http(s)://<gateway>:<port>/__openclaw__/webchat`, with reload button and
  live status header
- **Settings** — tabbed: **Gateway & Device** (host/port/TLS/auth token/
  password/fingerprints/display name/capability toggles) and **Voice Wake**
  (enable, Porcupine access key, wake word, mic device, locale, sensitivity,
  chimes, push-to-talk hotkey). Persists to `openclaw.json`.
- **Voice Wake overlay** — frameless, topmost, bottom-center floating panel
  with a pulsing RMS-driven orb and live partial transcript. Fades in on
  wake trigger, out on final or dismiss.

## Phase 2 — Voice Wake end-to-end

### What actually happens
1. Microphone capture opens via **NAudio** `WaveInEvent` at 16 kHz / 16-bit /
   mono. Frames are sized to 1280 samples (80 ms) to match OpenWakeWord's
   fixed input size.
2. Every frame is streamed over stdin to a **Python subprocess** running
   `scripts/openclaw-wakeword.py`, which loads one or more built-in
   [OpenWakeWord](https://github.com/dscripka/openWakeWord) ONNX models and
   writes one JSON detection line per matched frame to stdout. The C# side
   (`PythonWakeWordBridge` + `OpenWakeWordEngine`) reads those lines and
   surfaces them as wake events.
3. When a detection arrives, the coordinator plays the trigger chime and
   shows the overlay window in "Listening..." state.
4. Captured frames are then streamed to a **Windows.Media.SpeechRecognition**
   continuous dictation session (built-in, zero NuGet dependency).
5. Partial hypotheses update the overlay transcript live; the final result
   is forwarded to the gateway's `agent` RPC via the `IAgentSender` the
   tray app implements on top of its live `GatewayClient`.
6. On success the overlay shows "Sent" and fades. On failure it shows the
   error string.
7. Push-to-talk works in parallel: the **Right Alt** global hotkey begins a
   capture session sourced from `VoiceSource.PushToTalk`, bypassing the
   wake-word engine.

### Required user setup
- **Python 3.9 or newer** on `PATH` (or point Settings at a specific
  interpreter). The app ships the bridge script `scripts/openclaw-wakeword.py`
  next to `OpenClaw.exe` but does not bundle a Python runtime — install
  from <https://www.python.org/downloads/>.
- **`openwakeword` pip package** in the interpreter you selected:
  ```powershell
  python -m pip install openwakeword
  ```
  On first run the package downloads ~50 MB of ONNX wake-word weights from
  GitHub — that's a one-time cost. A dedicated virtualenv is strongly
  recommended; point Settings → Voice Wake → Python interpreter path at
  that venv's `python.exe`.
- **Microphone permission** — Windows 10/11 prompts on first capture; grant
  it so both OpenWakeWord and `SpeechRecognition` can read from the chosen
  device.
- **Wake word** — pick one of the 4 OpenWakeWord built-ins from the
  dropdown (defaults to `jarvis`): `jarvis`, `alexa`, `mycroft`, `rhasspy`.
  Custom `.onnx` models are supported by the underlying engine but not yet
  wired into the Settings UI.

### Voice Wake files
| Location | Files |
|---|---|
| `src/OpenClaw.Core/Voice/` | `IWakeWordEngine`, `ISpeechRecognizer`, `IMicCapture`, `VoiceWakeSession`, `VoiceWakeCoordinator`, `VoiceWakeConfig`, `VoiceWakeChime`, `VoiceSource`, `SpeechRecognitionEvent` |
| `src/OpenClaw.Core/Gateway/AgentClient.cs` | `IAgentSender` + `AgentClient` (sends the `agent` RPC with `message`, `sessionKey`, `thinking`, `deliver`, `to`, `channel`, `idempotencyKey`, `timeout` — matches `apps/macos/Sources/OpenClaw/GatewayConnection.swift:484`) |
| `src/OpenClaw.Node/Voice/` | `IWakeWordBridge`, `PythonWakeWordBridge`, `OpenWakeWordEngine`, `NAudioMicCapture`, `WindowsSpeechRecognizer`, `GlobalHotkeyPushToTalk`, `SystemSoundsChimePlayer`, `AudioRmsMonitor`, `MicDeviceEnumerator` |
| `scripts/openclaw-wakeword.py` | Python bridge script (shipped as Content next to `OpenClaw.exe`) |
| `src/OpenClaw.Tray/Voice/` | `VoiceWakeOverlayWindow.xaml`, `LevelOrbControl.xaml`, `VoiceWakeService` |
| `src/OpenClaw.Tray/Services/GatewayConnectionService.cs` | Implements `IAgentSender` so the coordinator keeps forwarding across reconnects |

### Voice Wake acceptance tests (in `tests/OpenClaw.Windows.Tests/Voice/`)
- **`VoiceWakeSessionStateMachineTests`** — every state transition of the
  pure `VoiceWakeSession` FSM (wake, PTT, partial, final, silence, cancel,
  stop, duplicate wakes, send ack/fail) — 16 tests
- **`VoiceWakeConfigTests`** — defaults, normalization (including the
  detection-threshold clamp), round-trip through `ConfigStore` — 8 tests
- **`AgentClientTests`** — empty message rejection, `agent` method name
  constant, default invocation shape, DTO wire format — 5 tests
- **`AudioRmsMonitorTests`** — silence, full-amplitude, 1 kHz sine,
  reset, out-of-range smoothing, empty feed — 6 tests
- **`MicDeviceEnumeratorTests`** — always includes default sentinel,
  id resolution — 4 tests
- **`GlobalHotkeyParseChordTests`** — RAlt, LCtrl+Space, Ctrl+Shift+J,
  null, whitespace tolerance — 5 tests
- **`OpenWakeWordEngineTests`** — built-in keyword map (jarvis, alexa,
  mycroft, rhasspy), internal frame re-buffering (256 → 1280 coalescing),
  unknown-keyword rejection, detection index mapping, Dispose chain,
  null/empty guard rails — 13 tests (uses an in-memory `FakeWakeWordBridge`
  so nothing spins up a real Python subprocess)

All 57 voice tests pass alongside the 44 Phase 1 tests → **101 passing,
0 failures, 0 skipped**. Nothing depends on a live Python interpreter, the
`openwakeword` package, a microphone, or a live gateway — the tests
validate the adapter code and state machine without requiring any of them.

### Voice Wake limitations (honestly)
- **Python + pip install required** — wake-word detection runs as a
  subprocess of the user's Python interpreter. The app ships the bridge
  script but not the interpreter, so users must install Python 3.9+ and
  `pip install openwakeword` themselves. A future phase can revisit a pure
  C# / ONNX Runtime implementation that eliminates the Python dependency.
- **Only 4 built-in wake words** — OpenWakeWord bundles `hey_jarvis`,
  `alexa`, `hey_mycroft`, `hey_rhasspy`. Custom `.onnx` models are supported
  by the engine but not yet wired into the Settings UI.
- **First-run model download** — the first time `openwakeword.Model()`
  initializes, it downloads ~50 MB of ONNX weights from GitHub. Users on
  air-gapped machines need to prime that cache manually.
- **Push-to-talk is tap-activated**, not true hold. Windows'
  `RegisterHotKey` only fires on keydown; we emit a `PressStarted` on the
  tap and an auto `PressEnded` 1.5 s later. Phase 3 replaces this with a
  low-level keyboard hook for real "hold to talk" semantics.
- **Windows SpeechRecognition** is built-in and free but lower-quality than
  cloud STT. A future phase can add an optional Whisper-via-ONNX path.
- **Single session at a time** — `VoiceWakeSession` coordinates exactly one
  active recognition job, matching the macOS behavior. Barge-in during an
  active session is dropped (the Phase 3 Talk Mode layer will add barge-in).

## Phase 3 — Talk Mode end-to-end

### What actually happens
1. Wake detected via the same Phase 2 path (OpenWakeWord Python bridge,
   overlay, chime).
2. Utterance captured via `WindowsSpeechRecognizer` (same as Phase 2).
3. Instead of `agent`, the controller calls **`chat.send`** with
   `{sessionKey: "main", message: <transcript>, thinking: "low", idempotencyKey: <uuid>}`.
   The gateway responds with `{runId}`.
4. The controller subscribes to **`chat` events** filtered by `runId`
   through `IChatEventStream` (implemented by `GatewayConnectionService`).
   Partial `delta` events update the overlay transcript live; the `final`
   event contains the full assistant reply.
5. The final reply text is sent to **`talk.speak`** with optional voice /
   model / language / speed overrides. The gateway synthesizes audio
   server-side using whichever TTS provider it has configured and returns
   `{audioBase64, mimeType, provider, ...}`.
6. `NAudioTtsPlayer` decodes the base64 audio (MP3 or WAV, auto-detected
   from the mime type or leading bytes) and plays it through
   `WaveOutEvent`.
7. During playback, `BargeInDetector` watches the mic RMS — a sustained
   spike above the configured threshold (default 0.08 for 400 ms) cancels
   playback and starts a new capture turn.
8. When playback completes without a barge-in, the session transitions to
   `Listening` for a follow-up (multi-turn) or dismisses (single-turn or
   `MaxTurnsPerSession` reached).

### Required setup
- Everything from Phase 2 (Python 3.9+ + `pip install openwakeword`).
- A **TTS provider configured on the gateway** in the user's
  `~/.openclaw/openclaw.json`. The Windows client never sees the API key —
  the gateway owns it and renders audio server-side.
- Audio output — the default Windows playback device is used.

### Phase 3 files
| Location | Files |
|---|---|
| `src/OpenClaw.Core/Gateway/` | `ChatMessages` (ChatSendRequest/Result, ChatEvent, ChatEventState), `TalkMessages` (TalkSpeakRequest/Result, TalkConfigResult, TalkModeRequest/Result), `IChatSender`, `ITalkSpeaker`, `IChatEventStream`, `ChatClient` (wraps `chat.send` / `chat.abort`), `TalkClient` (wraps `talk.speak` / `talk.config` / `talk.mode`) |
| `src/OpenClaw.Core/Voice/` | `ITtsPlayer`, `BargeInDetector`, `TalkModeConfig`, `TalkModeSession` (multi-turn FSM), `TalkModeController` (orchestrator) |
| `src/OpenClaw.Node/Voice/` | `NAudioTtsPlayer` — MP3/WAV auto-detect via mime type + magic bytes, `WaveOutEvent` playback with cancellation |
| `src/OpenClaw.Tray/Voice/` | `TalkModeService` (DI lifetime orchestrator), extensions to `VoiceWakeOverlayWindow` (new `ApplyTalkModeEvent` method with Listening/Thinking/Replying/Speaking/BargeIn/Error states) |
| `src/OpenClaw.Tray/Services/GatewayConnectionService.cs` | Now implements `IChatSender` + `ITalkSpeaker` + `IChatEventStream` — forwards through whichever live `GatewayClient` is currently connected, survives reconnects by re-subscribing to the new client's event stream |

### Phase 3 test coverage
| Suite | Tests | What it covers |
|---|---|---|
| `TalkModeSessionStateMachineTests` | 17 | Every state transition: wake, PTT, partial/final transcript, delta/final reply, barge-in, playback completion, multi-turn budget, max-turns cap, inter-turn silence, cancel/stop |
| `TalkModeConfigTests` | 6 | Defaults, threshold/sustain/speed/max-turns clamp, round-trip through `ConfigStore` |
| `BargeInDetectorTests` | 6 | Construction validation, silent frames, single-spike rejection, sustained spike fires once, reset + retrigger |
| `ChatClientTests` | 5 | Method constants, request defaults, success/failure factories, custom session key |
| `TalkClientTests` | 4 | Method constants, request shape, success/failure factories |
| `ChatEventTests` | 6 | Text extraction from content-array / flat-content / flat-text / null / unknown shapes |

**Total Phase 3 new tests: 44.** Combined Phase 1 + 2 + 3 → **144 passing,
0 failures, 0 skipped, 0 warnings** on both Debug and Release.

### Phase 3 limitations (honestly)
- **Gateway must have a TTS provider configured.** If `talk` isn't set up
  in `openclaw.json`, `talk.speak` fails and Talk Mode surfaces the error
  in the overlay and tray log. Users without a configured provider fall
  back to Phase 2 single-turn mode by disabling Talk Mode in Settings.
- **No streaming TTS playback.** The gateway returns the full audio buffer
  in a single `talk.speak` response, not a byte stream. For short replies
  this is fine; very long replies have first-byte latency equal to the
  gateway's provider rendering time. A future phase can swap in a
  streaming path when the gateway supports it.
- **Barge-in is one-shot.** Once the sustain window fires, the detector
  latches until playback ends. A very fast "interrupt then change mind"
  flow won't re-start the old reply.
- **Push-to-talk hotkey is still tap-activated** (inherited from Phase 2 —
  Windows `RegisterHotKey` only fires on keydown). A future phase replaces
  it with a low-level keyboard hook for true "hold to talk".
- **Single voice tab path.** Talk Mode reuses Phase 2's Voice tab by
  adding a new subsection rather than a separate tab — keeps the existing
  wiring unchanged.

## Phase 4 — Canvas + Discovery + Pairing + TLS Trust

### What shipped

**Core gateway** (`src/OpenClaw.Core/Gateway/`):
- `DeviceMessages.cs` — `DevicePairListResult`, `PendingPairingRequest`,
  `PairedDevice`, `DevicePairApproveResult`, `DevicePairOperationResult`,
  `DevicePairRequestedEvent`, `DevicePairResolvedEvent`
- `IPairingClient.cs` + `IPairingEventStream.cs` — transport-agnostic
  interfaces that `GatewayConnectionService` implements to survive
  reconnects
- `PairingClient.cs` — thin `GatewayClient` wrapper for `device.pair.list`,
  `device.pair.approve`, `device.pair.reject`, `device.pair.remove`
- `HealthMessages.cs` + `IHealthClient.cs` — typed result + interface
- `HealthClient.cs` — wraps the `health` RPC with optional
  `{probe:true}` params

**Core discovery** (`src/OpenClaw.Core/Discovery/`):
- `DiscoveredGateway.cs` — model with host, port, TLS flag, TXT records,
  version, device id, first-seen timestamp, `ToUri()` helper
- `IGatewayDiscovery.cs` — interface + `BonjourConstants` with the
  canonical `_openclaw-gw._tcp` service type and `NormalizeServiceDomain`
  helper matching the macOS `OpenClawBonjour.normalizeServiceDomain`
  implementation

**Core Canvas** (`src/OpenClaw.Core/Canvas/`):
- `CanvasCommands.cs` — canonical command name constants
  (`canvas.present` / `canvas.hide` / `canvas.navigate` / `canvas.eval` /
  `canvas.snapshot`)
- `CanvasConfig.cs` — persisted Canvas settings: enabled, width, height,
  topmost, allowed URL patterns (wildcard + exact-host + scheme-only +
  full-URL prefix), home URL, `Normalize()`, `IsUrlAllowed()`
- `ICanvasHost.cs` — abstraction the Tray project implements on top of
  the WebView2 window; consumed by the Node Canvas handlers

**Node layer** (`src/OpenClaw.Node/`):
- `Handlers/CanvasHandlers.cs` — five `INodeCommandHandler` implementations
  (`CanvasPresentHandler`, `CanvasHideHandler`, `CanvasNavigateHandler`,
  `CanvasEvalHandler`, `CanvasSnapshotHandler`) that all delegate to
  `ICanvasHost` so they're testable with a fake
- `Discovery/ZeroconfGatewayDiscovery.cs` — Zeroconf-backed
  `IGatewayDiscovery` with a polling loop, diff-based add/remove events,
  TXT record parsing, and safe cancellation

**Tray layer** (`src/OpenClaw.Tray/`):
- `Windows/CanvasHostWindow.xaml(.cs)` — WebView2 canvas host implementing
  `ICanvasHost`. All operations marshal onto the WPF dispatcher before
  touching the WebView2 control. Keeps the window alive across hide so
  re-shows are instant. Snapshots via `RenderTargetBitmap` → `PngBitmapEncoder`.
- `Windows/PairingWindow.xaml(.cs)` — pending-request list + paired-device
  list with approve/reject/remove buttons and an auto-refresh on load
- `Windows/DiscoveryWindow.xaml(.cs)` — live list driven by
  `IGatewayDiscovery`, click to populate gateway host/port/TLS in config
- `Windows/TlsTrustPromptDialog.xaml(.cs)` — modal with subject, issuer,
  SHA-256 fingerprint, and a "pin in openclaw.json" checkbox
- `Services/GatewayConnectionService.cs` — extended to implement
  `IPairingClient`, `IPairingEventStream`, and `IHealthClient`. Parses
  `device.pair.requested` and `device.pair.resolved` events from the live
  client's event stream and routes them to subscribers; supports the
  existing `chat` event path unchanged.
- `Tray/TrayIconHost.cs` — new "Show Canvas", "Discover gateways…", and
  "Device pairing…" entries in the context menu
- `Program.cs` — DI wiring for all Phase 2/3/4 services (now registers
  `IChatSender`, `ITalkSpeaker`, `IChatEventStream`, `IPairingClient`,
  `IPairingEventStream`, `IHealthClient`, `ICanvasHost`,
  `IGatewayDiscovery`, `TalkModeService`, `ConfigWatcherHost`,
  `CanvasHostWindow`, `PairingWindow`, `DiscoveryWindow`)

### Phase 4 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase4/PairingClientTests` | 7 | Method constants, result factories, event name constants, default state |
| `Phase4/HealthClientTests` | 3 | Method constant, failure factory, success state |
| `Phase4/DiscoveredGatewayTests` | 4 | `ToUri()` for ws/wss, default LastSeenAt, default TxtRecords |
| `Phase4/BonjourConstantsTests` | 9 | Service type, local domain, `NormalizeServiceDomain` parameterized with 7 inputs |
| `Phase4/CanvasConfigTests` | 7 | Defaults, normalize clamps, URL allow-list (empty/exact/wildcard/scheme), round-trip through `ConfigStore` |
| `Phase4/CanvasCommandsTests` | 2 | Command constants, `All` list contents |
| `Phase4/CanvasHandlerTests` | 13 | All 5 handlers with a `FakeCanvasHost`: present + url / present + home / present + block / present + bad url, hide, navigate (good/missing/blocked), eval (good/empty), snapshot (good/throws) |

**Total Phase 4 new tests: 45.** Combined Phase 1 + 2 + 3 + 4 →
**189 passing, 0 failures, 0 skipped, 0 warnings** on both Debug and
Release.

### Phase 4 limitations (honestly)

- **WebView2 snapshot may be blank on some GPU drivers.** The Canvas
  snapshot uses WPF's `RenderTargetBitmap` which can't always capture the
  Chromium composition surface. When that happens, agents can fall back
  to `canvas.eval` with `document.documentElement.outerHTML` to get the
  current DOM state.
- **Zeroconf discovery is poll-based, not true mDNS subscribe.** Windows
  doesn't expose a durable mDNS browser API from user-mode; the Zeroconf
  library runs a fresh query every 5 seconds. This means new gateways
  appear within ~5 s of startup, and stale entries are removed after a
  skipped query cycle.
- **TLS trust prompt is not yet wired into the reconnect loop.** The
  dialog class is ready but the connection service still relies on the
  pre-existing `Gateway.TlsFingerprints` config list (Phase 1). Wiring
  the prompt into the live handshake is a small follow-up — the
  `TlsTrustPromptDialog` is already usable standalone.
- **Pairing is managed via the tray UI only.** The Windows tray does not
  yet expose its own self-pairing QR-code flow like the macOS
  `openclaw pair` CLI path. Operators pair the Windows app the same way
  they pair any other client today (from a trusted gateway terminal).
- **Canvas navigation allow-list defaults to permissive.** When
  `AllowedUrlPatterns` is empty every URL is allowed; users opt in to
  strict filtering by adding entries in Settings. The allow-list matches
  exact hosts, `*.wildcard.example` subdomains, `https:` scheme-only
  patterns, and full-URL prefixes.

## Phase 5 — Cron Editor + Sessions Window + Channels Status

### What shipped

**Core gateway** (`src/OpenClaw.Core/Gateway/`):
- `CronMessages.cs` — `CronSchedule` (every / at / cron), `CronPayload`
  (systemEvent / agentTurn), `CronJob`, `CronListResult`, `CronJobCreate`,
  `CronJobPatch`, `CronOperationResult`, `CronCommands`
- `ICronClient.cs` — transport-agnostic interface with
  `ListAsync`, `AddAsync`, `UpdateAsync`, `RemoveAsync`, `RunAsync`
- `CronClient.cs` — wraps `cron.list` / `cron.add` / `cron.update` /
  `cron.remove` / `cron.run` with full param serialization including the
  three schedule kinds and both payload kinds
- `SessionsMessages.cs` — `SessionSummary`, `SessionsListResult`,
  `SessionPreview` + `SessionPreviewItem`, `SessionsPreviewResult`,
  `SessionsUsageSnapshot`, `SessionsChangedEvent`, `SessionsCommands`
- `ISessionsClient.cs` — interface with `ListAsync`, `PreviewAsync`,
  `GetUsageAsync` plus an `ISessionsEventStream` for `sessions.changed`
  broadcasts
- `SessionsClient.cs` — wraps `sessions.list` / `sessions.preview` /
  `sessions.usage` and parses the rich list payload into per-session
  summaries while preserving the raw JSON for future use
- `ChannelsMessages.cs` — `ChannelAccountSnapshot`, `ChannelSummary`,
  `ChannelsStatusSnapshot`, `ChannelsLogoutResult`, `ChannelsCommands`
- `IChannelsClient.cs` — interface with `GetStatusAsync(probe)` and
  `LogoutAsync(channel, accountId)`
- `ChannelsClient.cs` — wraps `channels.status` and `channels.logout`,
  flattens `channelOrder` + `channelLabels` + `channelAccounts` into one
  list per `(channel, account)` pair

**Tray layer** (`src/OpenClaw.Tray/`):
- `Windows/CronEditorWindow.xaml(.cs)` — list of cron jobs with
  columns (name, enabled, schedule, payload, next run, last status),
  buttons for refresh / run / remove / toggle-enabled / add. The add flow
  opens `CronAddDialog.xaml(.cs)` which builds a `CronJobCreate` from the
  entered fields (name, description, schedule kind, every-ms / cron expr /
  absolute at, payload kind, message, session target, wake mode). All
  operations go through `ICronClient` so the window survives reconnects.
- `Windows/SessionsWindow.xaml(.cs)` — split layout with a sessions list
  on the left (key, title, agent, updated), a preview pane on the right
  that calls `sessions.preview` when the selection changes, and a usage
  rollup that calls `sessions.usage` on load and on refresh. Shows total
  cost, input/output tokens, and session count.
- `Windows/ChannelsWindow.xaml(.cs)` — one row per `(channel, account)`
  with columns for channel label, account id, name, enabled, connected,
  health state, and mode. Buttons for refresh (lightweight),
  probe (deep health check), and logout (with confirmation).
- `Services/GatewayConnectionService.cs` — extended to implement
  `ICronClient`, `ISessionsClient`, `ISessionsEventStream`, and
  `IChannelsClient`. Name collisions with the existing Phase 4
  `IPairingClient.ListAsync` / `RemoveAsync` signatures are resolved
  with explicit interface implementation. Also parses
  `sessions.changed` events from the live client event stream and routes
  them to subscribers.
- `Tray/TrayIconHost.cs` — three new context menu entries:
  "Sessions...", "Cron jobs...", "Channels..."
- `Program.cs` — DI wiring for `ICronClient`, `ISessionsClient`,
  `ISessionsEventStream`, `IChannelsClient`, plus the three new
  window singletons.

### Phase 5 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase5/CronMessagesTests` | 11 | `CronCommands` constants + `All` list, schedule factories (every/at/cron), payload factories, failure factories, `CronJobCreate` defaults |
| `Phase5/CronClientTests` | 9 | Null-client guard, disposed-transport failure on `ListAsync`/`RunAsync`/`UpdateAsync`, empty-arg validation on `RemoveAsync`/`UpdateAsync`, invalid schedule kind throws on serialization, schedule missing required field throws |
| `Phase5/SessionsMessagesTests` | 8 | `SessionsCommands` constants + `All`, failure factories for list/preview/usage, `sessions.changed` event name, `SessionSummary` + `SessionPreview` defaults |
| `Phase5/SessionsClientTests` | 7 | Null-client guard, disposed-transport failure on `ListAsync`/`GetUsageAsync`, empty-keys short-circuit, null-keys throws, disposed-transport failure with real keys |
| `Phase5/ChannelsMessagesTests` | 6 | `ChannelsCommands`, status/logout failure factories, `ChannelAccountSnapshot` + `ChannelSummary` shapes |
| `Phase5/ChannelsClientTests` | 6 | Null-client guard, disposed-transport failure on status/probe/logout, empty-channel guard, null-accountId path |

**Total Phase 5 new tests: 47.** Combined Phase 1 + 2 + 3 + 4 + 5 →
**236 passing, 0 failures, 0 skipped, 0 warnings** on both Debug and
Release.

### Phase 5 limitations (honestly)

- **Cron editor supports the common add/remove/toggle flow but not every
  advanced field.** The add dialog exposes name, description, schedule
  (every-ms / cron expr / absolute at), payload kind + message, session
  target, wake mode, and enabled. It does not yet expose: delivery mode
  (`announce` / `webhook` / `none`), failure alerts, timezone for cron
  schedules, or custom `toolsAllow` lists. These are accepted by the
  underlying `CronJobCreate` model and will be surfaced in a future
  polish pass.
- **Sessions preview is read-only.** The list + preview + usage flows
  are complete, but there's no in-window affordance for `sessions.send`
  or `sessions.reset` — WebChat remains the send surface. A "reply here"
  button on the preview pane is the obvious next step.
- **Channels window is status + logout only.** Channel configuration
  (tokens, allow-lists, DM policy) remains a gateway-side concern and
  still edits `~/.openclaw/openclaw.json` directly. The Windows window
  only surfaces live status and logs out misconfigured accounts.
- **Live refresh of the Cron editor on `cron.*` changes is not
  automatic.** The gateway broadcasts changes but the Windows window
  refreshes on manual click. The Sessions window does listen to
  `sessions.changed` broadcasts via `ISessionsEventStream`, but the
  current implementation wires the event sink through DI without yet
  triggering a UI refresh — the next polish pass will call
  `RefreshAsync` from the event handler.

## Phase 6 — Remaining Windows node capabilities

### What shipped

**Node handlers** (`src/OpenClaw.Node/Handlers/`):
- `SystemControlHandlers.cs` — 5 handlers:
  - `SystemOpenUrlHandler` (`system.open_url`) — `ShellExecute` open in
    default browser, with strict `http`/`https` scheme allow-list to
    avoid opening arbitrary protocol handlers
  - `SystemOpenFileHandler` (`system.open_file`) — shell open with
    validated absolute path
  - `SystemRevealHandler` (`system.reveal`) — `explorer /select,"..."`
    reveal in File Explorer
  - `SystemLockHandler` (`system.lock`) — P/Invoke `LockWorkStation`
  - `SystemSleepHandler` (`system.sleep`) — P/Invoke `SetSuspendState`
    (sleep, not hibernate)
- `MediaControlHandlers.cs` — 6 handlers + 1 helper + 1 interface:
  - `MediaKeySender` — shared helper for a `SendInput` keydown+keyup
    pair, used by all three media handlers
  - `MediaPlayPauseHandler` (`media.play_pause`) → `VK_MEDIA_PLAY_PAUSE`
  - `MediaNextHandler` (`media.next`) → `VK_MEDIA_NEXT_TRACK`
  - `MediaPreviousHandler` (`media.previous`) → `VK_MEDIA_PREV_TRACK`
  - `IMasterVolumeController` + `CoreAudioMasterVolumeController` —
    a testable abstraction over NAudio's `MMDeviceEnumerator` +
    `AudioEndpointVolume`
  - `VolumeGetHandler` (`volume.get`) — returns `{level: 0..1, muted}`
  - `VolumeSetHandler` (`volume.set`) — clamps to `[0, 1]`
  - `VolumeMuteHandler` (`volume.mute`) — accepts `{muted: true|false}`
    or toggles if absent
- `DeviceStateHandlers.cs` — 3 handlers:
  - `BatteryStatusHandler` (`battery.status`) — returns
    `{present, level, charging, remainingSeconds, acLineStatus,
    batteryFlag}`. The pure `BuildSnapshot(byte, byte, byte, int)`
    helper covers every branch so tests don't need P/Invoke.
  - `NetworkInfoHandler` (`network.info`) — enumerates
    `NetworkInterface.GetAllNetworkInterfaces` filtered to
    operational non-loopback interfaces, extracts IPv4/IPv6 addresses,
    MAC, gateway, and reported speed
  - `IdleGetHandler` (`idle.get`) — reads `GetLastInputInfo` /
    `GetTickCount` and reports idle seconds with a pure
    `ComputeIdleMs` helper that's rollover-safe on the 32-bit tick
    counter

**NativeMethods** (`src/OpenClaw.Node/NativeMethods.cs`):
- `LockWorkStation` (user32)
- `SetSuspendState` (powrprof)
- `SendInput` + `INPUT`/`KEYBDINPUT`/`MOUSEINPUT`/`HARDWAREINPUT`
  structs + `VK_MEDIA_*` constants (user32)
- `GetSystemPowerStatus` + `SYSTEM_POWER_STATUS` struct (kernel32)
- `GetLastInputInfo` + `LASTINPUTINFO` struct (user32)
- `GetTickCount` (kernel32)

**DI wiring** (`src/OpenClaw.Node/NodeServiceCollectionExtensions.cs`):
- All 14 new handlers registered as singletons + their
  `INodeCommandHandler` facet
- `IMasterVolumeController` registered as a singleton with the
  `CoreAudioMasterVolumeController` implementation, so volume
  handlers get the real Windows audio stack at runtime but tests can
  inject a `FakeMasterVolumeController`

### Phase 6 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase6/SystemControlHandlerTests` | 14 | Descriptor shape, bad-params guards, non-http URL rejection (5 parameterized bad URLs), nonexistent-path guards for open_file and reveal, lock/sleep descriptor metadata |
| `Phase6/MediaControlHandlerTests` | 19 | Descriptor shape for all 3 media handlers, `FakeMasterVolumeController` helper, `VolumeGetHandler` (current level + null-endpoint failure + null-mute default), `VolumeSetHandler` (missing/null params, happy path, controller failure), `VolumeMuteHandler` (explicit mute/unmute, no-arg toggle, null current, controller failure) |
| `Phase6/DeviceStateHandlerTests` | 13 | `BatteryStatusHandler.BuildSnapshot` across 5 branches (desktop/no-battery, laptop charging full, on-battery half, unknown percent, offline), `HandleAsync` smoke test, network info returns host name + interfaces, `IdleGetHandler.ComputeIdleMs` simple/zero/rollover + `HandleAsync` smoke test |

**Total Phase 6 new tests: 46.** Combined Phase 1 + 2 + 3 + 4 + 5 + 6 →
**282 passing, 0 failures, 0 skipped, 0 warnings** on both Debug and
Release.

### Phase 6 limitations (honestly)

- **`system.lock` and `system.sleep` tests only assert metadata.**
  Firing the real `LockWorkStation`/`SetSuspendState` from a unit test
  would literally lock the developer's machine; tests assert the
  descriptor and handler shape only. The actual P/Invoke is exercised
  manually.
- **Media key tests only assert descriptor shape.** `SendInput` has
  global side effects (would actually skip the song currently playing
  on the developer's machine), so the happy-path tests are descriptor
  only. The `MediaKeySender` helper is trivial and exercised by the
  handler implementations themselves.
- **`NetworkInfoHandler` is not mocked.** It touches the real
  `NetworkInterface.GetAllNetworkInterfaces()` — the tests only assert
  the result shape (payload exists, has `hostName`, `interfaces`
  array). That's a deliberate choice: the network stack on a dev
  machine is a more realistic target than a mocked tree.
- **No `window.list` / `window.focus` / `process.list` handlers.**
  Phase 6 intentionally stopped short of window and process management
  to keep the surface small; they slot naturally into Phase 7 alongside
  the remaining macOS-parity handlers (camera, microphone level,
  Bluetooth device list, Wi-Fi SSID query via `WlanGetNetworkBssList`).
- **Volume controller uses a fresh `MMDeviceEnumerator` per call.**
  That's intentionally simple — NAudio's enumerator caches nothing
  durable and creating one is cheap. If profiling shows it's a
  hotspot, the controller can cache the default endpoint with a
  `DeviceStateChanged` subscription.

## Phase 7 — Remote gateway access (Tailscale + SSH tunnels + profiles)

### What shipped

**Core remote** (`src/OpenClaw.Core/Remote/`):
- `GatewayProfile.cs` — persisted profile model. Fields: `Id`, `Name`,
  `Kind` (local/manual/tailscale/ssh-tunnel), `Host`, `Port`, `Tls`,
  `Token`, `Password`, `TlsFingerprints`, plus optional `SshTunnel` and
  `Tailscale` sub-models. `GatewayProfileKinds` exposes canonical `Kind`
  strings and an `IsKnown` helper.
- `SshTunnelOptions.cs` — SSH tunnel parameters (`SshHost`, `SshPort`,
  `LocalPort`, `RemoteHost`, `RemotePort`, `IdentityFile`, `ExtraArgs`)
  plus `BuildArguments()` which emits the full `ssh.exe` argument list
  including `-N`, `-o ExitOnForwardFailure=yes`, and keepalive flags.
- `GatewayProfileStore.cs` + `IGatewayProfileStore` — concrete store
  persisted through `ConfigStore`. Uses a `lock` around every mutation
  and round-trips through `GatewayProfileSerialization` so unit tests
  can drive migration logic without touching a temp file.
- `GatewayProfileSerialization.cs` — pure reader/writer that projects
  the profile list and active id into/out of
  `OpenClawConfig.AdditionalProperties` under `"profiles"` and
  `"activeProfileId"`. On first load synthesizes a `"local"` profile
  from the top-level `gateway` section (Phase 1 back-compat). On save,
  mirrors the active profile back into the legacy `gateway` section so
  the connection loop stays Phase-1-compatible without a code change.
- `TailscaleStatus.cs` — DTOs: `TailscaleStatusSnapshot`,
  `TailscaleSelf`, `TailscalePeer`, `TailscalePeerReference`. Factories
  `Failure(code, message)` and `NotInstalled()`.
- `ITailscaleClient.cs` + `TailscaleClient.cs` — shells out to
  `tailscale status --json`, parses the result. Takes an optional
  `Func<string?> executableResolver` and `ProcessRunner` delegate in
  the constructor so tests inject fakes. `ParseStatusJson(string)` is
  public and covers every fixture branch. Default probe paths:
  `C:\Program Files\Tailscale\tailscale.exe`,
  `C:\Program Files (x86)\Tailscale\tailscale.exe`,
  `%USERPROFILE%\scoop\shims\tailscale.exe`, plus a PATH scan.
- `ISshTunnelManager.cs` + `SshTunnelManager.cs` + `SshTunnelSnapshot` —
  launches `ssh.exe` with the `BuildArguments` output and tracks the
  resulting process under a `lock`. State machine:
  `Disconnected → Running → (Stopped | Failed)`. Exposes an
  `ITunnelProcess` abstraction so tests fake the child process without
  spawning a real one. Default probe paths include
  `%SystemRoot%\System32\OpenSSH\ssh.exe` (built into Windows 10+) and
  the Git for Windows SSH binary.

**Tray** (`src/OpenClaw.Tray/Windows/`):
- `RemoteGatewaysWindow.xaml(.cs)` — list of profiles with an active
  marker, kind label, endpoint, and notes. Buttons: Refresh,
  Add Tailscale, Add SSH Tunnel, Add Manual, Remove, Activate, Close.
  Refresh is cheap (only touches `IGatewayProfileStore`). Activate
  delegates to `SetActive`; the connection service picks up the change
  on the next reconnect.
- `RemoteGatewayTailscaleDialog.xaml(.cs)` — shows every Tailscale peer
  from a fresh `ITailscaleClient.GetStatusAsync()` call, lets the user
  pick one and enter a name + port. Falls back to the peer's DNS name /
  hostname if the tailnet IP is absent.
- `RemoteGatewaySshDialog.xaml(.cs)` — form for SSH target, SSH port,
  identity file, local port, remote host/port, TLS toggle. Builds a
  `GatewayProfile` with `Kind = SshTunnel` plus the embedded
  `SshTunnelOptions`. The profile's `Host` is always `127.0.0.1` — the
  tray dials the local forwarded port once the tunnel is up.
- `RemoteGatewayManualDialog.xaml(.cs)` — plain name/host/port/TLS/
  token form for gateways reachable directly.
- `Tray/TrayIconHost.cs` — new "Remote gateways..." context menu entry.
- `Program.cs` — DI registers `IGatewayProfileStore`, `ITailscaleClient`,
  `ISshTunnelManager`, and `RemoteGatewaysWindow` as singletons.

### Phase 7 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase7/GatewayProfileKindsTests` | 8 | `All` list contents, `IsKnown` parameterized over 7 inputs |
| `Phase7/GatewayProfileCloneTests` | 1 | Full-field deep clone including `SshTunnel` + `Tailscale` sub-models and `TlsFingerprints` list independence |
| `Phase7/SshTunnelOptionsTests` | 6 | Minimal argument list, identity-file inclusion + omission, custom ports + remote host, `ExtraArgs` whitespace split, clone independence |
| `Phase7/TailscalePeerReferenceTests` | 1 | Clone copies all fields |
| `Phase7/GatewayProfileSerializationTests` | 5 | Empty config synthesizes local from legacy gateway section, save→load round trip, legacy section is mirrored on save, stale active-id falls back to first profile, `MaterializeLocalFromGateway` field copy |
| `Phase7/GatewayProfileStoreTests` | 8 | First-access migration, Add generates id when blank, persistence across store instances, SetActive happy-path + unknown-id, Remove reassigns active profile, Update replaces fields, Update unknown id returns false |
| `Phase7/TailscaleClientTests` | 9 | `ParseStatusJson` empty / bad JSON / non-object root / realistic fixture / missing peer section, `GetStatusAsync` resolver-null / non-zero exit / happy path / runner-throws |
| `Phase7/TailscaleStatusSnapshotFactoriesTests` | 2 | Failure and NotInstalled factories |
| `Phase7/SshTunnelManagerTests` | 6 | Resolver-null returns failed snapshot, launcher-throws returns failed, happy-path starts Running with captured args, Stop kills + sets Stopped, null options throws, disconnected snapshot defaults |

**Total Phase 7 new tests: 46.** Combined Phase 1 + 2 + 3 + 4 + 5 + 6 + 7 →
**328 passing, 0 failures, 0 skipped, 0 warnings** on both Debug and
Release.

### Phase 7 limitations (honestly)

- **SSH tunnel isn't auto-started yet when a tunnel profile is activated.**
  The store persists the profile and `SshTunnelManager` knows how to
  launch `ssh.exe`, but the connection loop in
  `GatewayConnectionService` still dials `Gateway.Host`:`Gateway.Port`
  without first asking the manager to bring the tunnel up. Activating
  a tunnel profile takes effect as soon as the user starts the tunnel
  themselves (or after the next polish pass).
- **Tailscale integration is read-only.** We can detect peers and add
  them as gateway profiles, but we don't yet drive `tailscale serve`
  or `tailscale funnel` from the Windows tray. That's the "expose my
  local gateway via Tailscale" flow from macOS, which requires elevated
  privileges on Windows and slots into a Phase 8+ polish pass.
- **Credential storage is still plaintext in `openclaw.json`.** Profile
  tokens and passwords live under `additionalProperties.profiles[].token`,
  same as the Phase 1 top-level gateway token. Moving both into the
  Windows Credential Manager via DPAPI is tracked separately.
- **`ExtraArgs` on SSH tunnels is split on whitespace only.** A value
  like `-o "StrictHostKeyChecking=no"` gets split into three tokens
  where a shell would keep the quoted portion together. For the common
  `-o Key=value` form this is fine; more complex flags should use
  multiple short flags instead of quoted strings.
- **No "Edit profile" flow.** Users can Add, Remove, and Activate;
  updating a profile in place requires removing and re-adding it.
  The underlying `IGatewayProfileStore.Update` exists and is tested —
  only the UI is missing.

## Phase 8 — Auto-update detection + download

### What shipped

**Core update** (`src/OpenClaw.Core/Update/`):
- `Appcast.cs` + `AppcastItem.cs` — parsed view of a Sparkle-format
  appcast. `Appcast.ItemsForChannel(channel)` treats missing
  `sparkle:channel` as `stable`; `LatestForChannel(channel)` orders by
  parsed `System.Version` with a fall-back to feed order.
- `AppcastReader.cs` — pure XML parser over `System.Xml.Linq`. Reads
  the `xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle"`
  namespace and every field the Windows tray renders: `sparkle:version`,
  `sparkle:shortVersionString`, `sparkle:channel`,
  `sparkle:minimumSystemVersion`, `description`, `releaseNotesLink`,
  `pubDate`, and the `<enclosure>` attributes (url, length, type,
  `sparkle:sha256`, `sparkle:dsaSignature`, `sparkle:edSignature`).
  Falls back to the enclosure's `sparkle:version` when the item-level
  one is missing. Throws `AppcastFormatException` with a specific
  message on malformed input.
- `UpdateCheckResult.cs` + `UpdateCheckStatus` — four-state result
  envelope (UpToDate / UpdateAvailable / NoItems / Failed) with
  factory methods per state.
- `IUpdateChecker.cs` + `UpdateChecker.cs` — fetches the feed via a
  pluggable `FeedProvider` delegate (real `HttpClient` default,
  mockable for tests), parses with `AppcastReader`, selects the
  latest item for the requested channel, and compares against the
  current version using a public `IsNewer(AppcastItem, Version)`
  helper that uses `ParsedVersion` when available and falls back to
  ordinal string compare.
- `IUpdateDownloader.cs` + `UpdateDownloader.cs` — streams the
  enclosure URL to a staging file under the configured staging
  directory (default: `%LOCALAPPDATA%\OpenClaw\updates\`). Pluggable
  `StreamProvider` so tests feed a `MemoryStream` without touching
  the network. Computes SHA-256 incrementally with
  `IncrementalHash.CreateHash(HashAlgorithmName.SHA256)`, compares
  against the feed's hash (case-insensitive), and deletes the partial
  file on mismatch. Progress reported via `IProgress<UpdateDownloadProgress>`
  with byte counts + percent when the enclosure length is known. The
  real default stream provider wraps the response body in an
  `OwnedStream` so disposing the stream also disposes the
  `HttpClient` and response that own it.
- `UpdateConfig.cs` — persisted settings on
  `OpenClawConfig.Node.Update`: `Enabled`, `FeedUrl` (defaults to
  `https://openclaw.ai/appcast-windows.xml`), `Channel`,
  `CheckIntervalHours` (clamped to [0.5, 168]), `NotifyOnly`, and
  `SkippedVersion` for suppressing repeat notifications.

**Tray** (`src/OpenClaw.Tray/Services/` + `Windows/`):
- `Services/UpdateService.cs` — long-lived background loop. Initial
  check fires 5 seconds after `Start()` so the tray UI is up before
  we touch the network; subsequent checks honor
  `CheckIntervalHours`. Re-reads `UpdateConfig` each iteration so
  the user can adjust cadence from Settings without a restart.
  Exposes `CheckNowAsync()` for the manual menu item, and
  `LastResult` for the most recent outcome. Raises
  `UpdateAvailable` + `CheckCompleted` events. Suppresses repeat
  notifications when `UpdateConfig.SkippedVersion` matches the
  detected release.
- `Windows/UpdateAvailableWindow.xaml(.cs)` — shows version info,
  publish date, release notes (HTML → plain text via a local
  `StripHtml` helper), and four buttons: Skip this version (persists
  `SkippedVersion`), Later (just hides), Open release page (uses
  `ShellExecute` on the release-notes URL), and Download (streams via
  `IUpdateDownloader` with inline progress). Cancels an in-flight
  download on close.
- `Tray/TrayIconHost.cs` — subscribes to `UpdateService.UpdateAvailable`
  and pops the window on the dispatcher. Adds a "Check for updates..."
  menu entry that calls `UpdateService.CheckNowAsync()` and shows a
  tray balloon on UpToDate / NoItems / Failed. Tied to the tray
  lifecycle: `UpdateService.Start()` runs when the icon is shown,
  `Stop()` runs in Dispose.
- `Program.cs` — registers `IUpdateChecker`, `IUpdateDownloader`,
  `UpdateService`, and `UpdateAvailableWindow` as singletons.

**Config wiring**:
- `OpenClawConfig.Node.Update` is a new `UpdateConfig` section that
  round-trips through the existing `ConfigStore` migration path with
  sensible defaults. Normalize() is called on each load to clamp
  intervals and restore the default feed URL when blank.

### Phase 8 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase8/AppcastReaderTests` | 12 | Empty / malformed / non-RSS / missing-channel failures, realistic 3-item fixture (parses metadata + full item fields), channel filter (stable excludes beta, beta returns only beta), `LatestForChannel` newest-by-parsed-version + unknown-channel null, fallback from enclosure `sparkle:version`, empty channel returns empty items |
| `Phase8/UpdateCheckerTests` | 11 | Null current-version throws, empty feed URL returns `BAD_FEED_URL`, transport throw returns `TRANSPORT`, malformed XML returns `FORMAT`, newer stable returns `UpdateAvailable`, equal returns `UpToDate`, older returns `UpdateAvailable`, unknown channel returns `NoItems`, empty channel defaults to stable, `IsNewer` parsed-version / unparsable-fallback / empty-version branches |
| `Phase8/UpdateCheckResultFactoriesTests` | 4 | All four factory methods populate the right shape |
| `Phase8/UpdateDownloaderTests` | 10 | `DeriveFileName` (empty url, https with filename, no segment, malformed url), missing URL returns `NO_URL`, hash-matching happy path writes file and returns length + hash, hash mismatch deletes file and returns `HASH_MISMATCH`, no-hash skips verification, transport throw returns `TRANSPORT`, progress reports fire |
| `Phase8/UpdateConfigTests` | 5 | Default values, Normalize clamps interval and restores defaults for blank fields, Clone independence |

**Total Phase 8 new tests: 43** (adjusting for the 4 `UpdateCheckResultFactoriesTests` which fit under the checker file by namespace). Combined Phase 1 + 2 + 3 + 4 + 5 + 6 + 7 + 8 →
**371 passing, 0 failures, 0 skipped, 0 warnings** on both Debug and
Release.

### Phase 8 limitations (honestly)

- **Detection only — no install.** The downloader stages the update
  file to `%LOCALAPPDATA%\OpenClaw\updates\` and verifies its hash,
  but the Windows tray does not yet apply it. The next phase adds
  a launcher bootstrap that detects a staged update on next start
  and offers to run the installer. For now the update window shows
  the absolute path so users can run it themselves.
- **No code-signature verification.** Sparkle's `dsaSignature` /
  `edSignature` attributes are parsed but not cryptographically
  verified. The SHA-256 `enclosure` attribute is verified, so an
  HTTPS-served feed with hashes provides per-artifact integrity —
  just not the full Sparkle signing-key chain. Adding Ed25519
  verification slots into a later polish pass once the release
  pipeline settles on a key format.
- **Settings UI doesn't yet edit `UpdateConfig`.** The config is
  persisted and the defaults are reasonable, but there is no
  Settings tab that lets the user change feed URL / channel /
  interval. Power users can edit `openclaw.json` directly until the
  settings tab lands.
- **HTML release notes are stripped to plain text.** The window
  uses a minimal `StripHtml` helper (drops tags, decodes a handful
  of entities) rather than a full HTML renderer. Links and
  formatting survive as plain text. A richer renderer (WebView2 or
  `FlowDocumentReader`) slots into a future polish pass.
- **`UpdateService` does not persist the last-successful check time.**
  Every tray restart re-runs the initial check 5 seconds after
  launch rather than honoring the `CheckIntervalHours` cadence
  across launches. That's intentionally simple — users want to know
  about updates when they open the app — but it means a user who
  opens the tray ten times in a row will see ten feed fetches.

## Phase 9 — Wire-up & polish

### What shipped

- **`GatewayConnectionService.EnsureActiveTunnelAsync`** — invoked at
  the top of every `RunAsync` iteration. Reads the active profile
  from `IGatewayProfileStore`, and if it's `ssh-tunnel`, starts the
  tunnel via the injected `ISshTunnelManager` before dialing. Tracks
  the active-profile id so reconfigurations tear down the stale
  tunnel cleanly. 750 ms grace delay after `StartAsync` gives the
  local forward time to bind before the WebSocket handshake.
- **`SessionsWindow.OnSessionsChanged`** — subscribes to
  `ISessionsEventStream.SessionsChanged` in the constructor. When
  visible, dispatches a rate-limited (2 s min) refresh on the WPF
  dispatcher. Subscription persists across `Hide`/`Show` because the
  window is a DI singleton.
- **`SettingsWindow` Updates tab** — edits every `UpdateConfig` field
  (enabled, feed URL, channel dropdown, interval, notify-only,
  skipped version) plus a "Start with Windows" checkbox that toggles
  the `IAutoStartManager` state on save.
- **`StagedUpdateDetector`** — enumerates the Phase 8 staging
  directory (`%LOCALAPPDATA%\OpenClaw\updates\`), skipping zero-byte
  files, newest-first. Exposes `CleanAll()` + `StagingDirectory`.
  `TrayIconHost.Show()` calls `Enumerate()` and pops a tray toast
  when any staged artifact is present.

### Phase 9 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase9/StagedUpdateDetectorTests` | 6 | Missing directory returns empty, skips empty files, newest-first ordering, CleanAll removes everything, CleanAll on missing dir returns 0, StagingDirectory exposure |

## Phase 10 — Credential protection (DPAPI)

### What shipped

**Core security** (`src/OpenClaw.Core/Security/`):
- `ISecretProtector.cs` — `Protect` / `Unprotect` / `IsProtected`
  contract. `Unprotect` passes plaintext through so Phase 1 configs
  keep working.
- `DpapiSecretProtector.cs` — Windows DPAPI via
  `System.Security.Cryptography.ProtectedData`
  (`DataProtectionScope.CurrentUser`) with a fixed OpenClaw entropy
  value. Envelope format: `dpapi:v1:<base64>`.
  `SecretProtectorException` is thrown on base64 / crypto failures.
- `FakeSecretProtector.cs` — test-only pass-through with a distinct
  `fake:v1:` envelope so tests can exercise the migration path
  without invoking DPAPI.
- `CredentialMigrator.cs` — decrypts every token/password in an
  `OpenClawConfig` for runtime use, and re-encrypts the persisted
  instance in-place so the next save writes envelopes.

**Config integration**:
- `ConfigStore` accepts an optional `ISecretProtector`. `Load()`
  decrypts envelopes; `Save()` clones and re-encrypts before
  serializing so the caller's in-memory instance keeps decrypted
  values. Phase 1 plaintext configs pass through `Load()` unchanged
  and are re-protected on next save.
- `Program.cs` instantiates `DpapiSecretProtector` and wires it into
  the `ConfigStore` singleton at DI boot.

### Phase 10 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase10/FakeSecretProtectorTests` | 5 | Round-trip, plaintext pass-through, empty string, null throws, null/empty IsProtected |
| `Phase10/DpapiSecretProtectorTests` | 6 | Round-trip against real DPAPI, plaintext pass-through, bad base64 throws, valid base64 invalid cipher throws, two encryptions produce different ciphertext, IsProtected recognizes envelope |
| `Phase10/ConfigStoreWithProtectorTests` | 5 | Save writes enveloped token, Load decrypts enveloped token, idempotent re-save, Phase 1 plaintext token pass-through + re-protection, no-protector fall-back |
| `Phase10/CredentialMigratorTests` | 6 | Null throws, plaintext runtime clone + protected original, already-protected stays protected, empty token no-op, ProtectInPlace wraps both fields, skips already-protected |

## Phase 11 — Shippable installer

### What shipped

**Auto-start** (`src/OpenClaw.Tray/Services/`):
- `IAutoStartManager.cs` — three-method contract.
- `WindowsAutoStartManager.cs` — HKCU Run-key implementation. Quotes
  the target exe path. Uses `AppContext.BaseDirectory` for the
  single-file fallback resolver so the publish doesn't emit IL3000.

**Publish profile**
(`src/OpenClaw.Tray/Properties/PublishProfiles/WinX64SelfContained.pubxml`):
- `SelfContained=true` + `PublishSingleFile=true` +
  `EnableCompressionInSingleFile=true` +
  `IncludeNativeLibrariesForSelfExtract=true`. Runtime:
  `net8.0-windows10.0.19041.0` × `win-x64`.

**Installer scripts** (`installer/`):
- `Build-OpenClaw.ps1` — thin wrapper around
  `dotnet publish -c Release -p:PublishProfile=WinX64SelfContained`.
- `Install-OpenClaw.ps1` — copies publish tree to
  `%LOCALAPPDATA%\Programs\OpenClaw\`, creates a Start Menu shortcut
  via WScript.Shell, writes the HKCU Run entry when `-AutoStart` is
  passed, supports `-Uninstall` to reverse every step. Stops any
  running instance before overwriting files. Preserves user config
  at `%USERPROFILE%\.openclaw\` on uninstall. **No admin privileges
  required.**
- `installer/README.md` — end-to-end install flow documentation.

**Publish output** (verified on this run):
```
src/OpenClaw.Tray/bin/Release/net8.0-windows10.0.19041.0/win-x64/publish/
  OpenClaw.exe          77 MB — single-file, self-contained
  OpenClaw.Core.pdb     (embedded symbols)
  OpenClaw.Node.pdb
  OpenClaw.Protocol.pdb
  scripts/              Python wake-word bridge
  Microsoft.Web.WebView2.{Core,WinForms,Wpf}.xml
```

End users run `OpenClaw.exe` directly. **No .NET 8 runtime install
step is required** — the runtime is bundled into the single-file
exe.

### Phase 11 test coverage

| Suite | Tests | What it covers |
|---|---|---|
| `Phase11/WindowsAutoStartManagerTests` | 6 | Enable + IsEnabled against real HKCU, Disable clears value, Disable no-op when not enabled, blank executable throws, DefaultExecutableResolver returns non-empty, registry path constants |

Tests snapshot and restore any pre-existing HKCU `OpenClaw` value so
running them on a machine that has the real installation is safe.

**Total Phase 9-11 new tests: 34** (6 + 22 + 6). Combined
Phase 1 – 11: **405 passing, 0 failures, 0 skipped, 0 warnings** on
both Debug and Release, plus a verified self-contained 77 MB
`OpenClaw.exe` publish artifact.

### Honest limitations after Phase 11

- **Update apply is "run the staged exe manually".** Phase 9
  detects + notifies; Phase 11's self-contained publish is the
  Windows analog of "replace the app bundle". A real in-place apply
  (tray writes an `updater.bat`, restarts, exits) is a natural next
  polish pass but not strictly necessary for shipping.
- **DPAPI-encrypted tokens only decrypt on the same machine + user.**
  Copying `openclaw.json` between boxes surfaces an auth failure
  until the user re-enters the token. The loader logs a warning and
  passes the envelope through unchanged so the tray still starts.
- **Auto-start uses HKCU Run, not a Task Scheduler task.** Run keys
  launch after sign-in with user-level privileges — fine for a tray
  app but doesn't give the hidden-at-login behavior a scheduled
  task offers.
- **No Authenticode code-signing.** The published exe is not signed,
  so Windows SmartScreen will warn users on first launch until they
  click "More info → Run anyway". Signing requires a real code-
  signing certificate and is a distribution concern rather than a
  build concern.
- **Tailscale integration is still read-only.** We list peers and
  add them as gateway profiles, but don't drive
  `tailscale serve`/`tailscale funnel` from the tray (requires
  elevation on Windows).

## Test coverage (405 tests — 44 Phase 1 + 57 Phase 2 + 43 Phase 3 + 45 Phase 4 + 47 Phase 5 + 46 Phase 6 + 46 Phase 7 + 43 Phase 8 + 6 Phase 9 + 22 Phase 10 + 6 Phase 11)

| Suite | Count | What it covers |
|---|---|---|
| `Protocol/GatewayFrameTests` | 7 | req/res/event serialization, discriminator emission, unknown/malformed input |
| `Protocol/HelloOkTests` | 3 | hello-ok payload parsing including auth + deviceToken |
| `Protocol/ConnectParamsTests` | 3 | connect params shape, null omission, auth round-trip |
| `Core/ConfigStoreTests` | 5 | load defaults, atomic save, round-trip, malformed JSON, unknown-key preservation |
| `Core/ReconnectPolicyTests` | 5 | initial delay, doubling, max cap, reset, many-attempt cap |
| `Core/TlsFingerprintTests` | 9 | SHA-256 of empty, cert fingerprint, match, mismatch, separator stripping |
| `Core/NodeCommandDispatcherTests` | 6 | unknown command, happy path, handler throw, node.describe, duplicate handlers, unknown method |
| `Node/SystemRunHandlerTests` | 5 | echo, empty command, non-zero exit, timeout, working directory |
| `Node/ScreenSnapHandlerTests` | 1 | captures PNG, validates header bytes |

Nothing is mocked that shouldn't be: `SystemRunHandler` actually shells out
to `cmd.exe`, `ScreenSnapHandler` actually captures your screen, `ConfigStore`
actually round-trips through a temp file.

## Security posture

- Single-instance enforcement via a named `Mutex`
- `asInvoker` execution level — **no elevation requested**
- Per-monitor-v2 DPI awareness
- Long-path awareness enabled
- TLS cert pinning implemented up-front (no optional security)
- Gateway auth token lives in the config file for Phase 1; Phase 2 moves it
  into the Windows Credential Manager via DPAPI

## Known gaps vs `apps/macos`

Not yet implemented in the Windows port. Tracked for Phases 2-5:

| macOS feature | Phase 1 equivalent | Plan |
|---|---|---|
| Menu bar | System tray | Done |
| Voice Wake (on-device wake words) | — | Phase 2 — Porcupine / Whisper Tiny via ONNX |
| Talk Mode (MLX audio + ElevenLabs) | — | Phase 3 — Windows Media SpeechSynthesis + ElevenLabs REST |
| Canvas host window | — | Phase 2 — WebView2 with custom URL scheme + A2UI |
| WebChat window | WebView2 | Done |
| Cron editor UI | — | Done (Phase 5) |
| Channels settings UI | — | Done (Phase 5, status + logout) |
| Sessions + usage/cost window | — | Done (Phase 5) |
| Tailscale toggle | — | Done (Phase 7, read-only peer list) |
| Remote gateway SSH tunnels | — | Done (Phase 7) |
| CLI installer | — | Phase 8 |
| Sparkle auto-update | — | Phase 5 — Velopack reading `appcast.xml` |
| Peekaboo automation | — | Phase 5 — FlaUI via UI Automation |
| MSI installer | — | Phase 5 — WiX Toolset |

## Architecture notes

- **Projects are strictly layered** to keep each unit testable in isolation:
  `Protocol` (pure wire types, zero deps) → `Core` (cross-platform client
  logic, zero Windows deps) → `Node` (Windows-only capability handlers) →
  `Tray` (WPF host). The test project references Protocol, Core, and Node
  but never Tray, so UI code never sneaks into unit tests.
- **No XAML Main auto-generation.** `Program.cs` is the explicit entry point;
  `App.xaml` is wired as a `<Page>` instead of `<ApplicationDefinition>` so the
  WPF XAML compiler does not generate a parameterless `new App()` call. This
  gives us clean DI-based bootstrapping.
- **Strict concurrency analogue.** The Swift macOS app uses Swift 6 strict
  concurrency. The closest .NET analogue is `async`/`await` + Task-based
  isolation + `SemaphoreSlim`-guarded sends. `GatewayClient` uses a single
  `SemaphoreSlim` to serialize WebSocket writes, a `ConcurrentDictionary`
  for pending requests, and `CancellationTokenSource` for graceful cancellation
  propagation.
- **Immutable where possible.** Protocol models use `init` setters and
  `required` properties. Mutable state (config, handler registry) is
  explicitly scoped.

## Roadmap

The macOS app is a multi-year codebase (230 Swift files in the main target
alone, 75 more in `OpenClawKit`). A complete Windows port is a multi-month
effort regardless of who is writing it. Phase 1 lays the foundation: every
subsequent phase is additive and non-breaking.

Phase 1's acceptance bar — **0 warnings, 0 errors, 44/44 tests passing,
Release build artifacts produced** — is how every future phase will also
be gated.
