using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Gateway;
using OpenClaw.Core.Memory;
using OpenClaw.Core.Node;
using OpenClaw.Core.Remote;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Tray.Services;

/// <summary>
/// Long-lived connection coordinator for the tray app. Builds a <see cref="GatewayClient"/>
/// from the current <see cref="OpenClawConfig"/>, wires the inbound request handler
/// to the <see cref="NodeCommandDispatcher"/>, and reconnects on failures.
///
/// Also implements <see cref="IAgentSender"/>, <see cref="IChatSender"/>,
/// <see cref="ITalkSpeaker"/>, <see cref="IChatEventStream"/>,
/// <see cref="IPairingClient"/>, <see cref="IPairingEventStream"/>,
/// <see cref="IHealthClient"/>, <see cref="ICronClient"/>,
/// <see cref="ISessionsClient"/>, <see cref="ISessionsEventStream"/>, and
/// <see cref="IChannelsClient"/> so every subsystem can forward through
/// whichever <see cref="GatewayClient"/> is currently connected — the
/// underlying client is swapped on every reconnect.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class GatewayConnectionService
    : IAgentSender, IChatSender, ITalkSpeaker, IChatEventStream,
      IPairingClient, IPairingEventStream, IHealthClient,
      ICronClient, ISessionsClient, ISessionsEventStream, IChannelsClient,
      IMemoryVaultClient
{
    public const int MinProtocolVersion = 1;
    public const int MaxProtocolVersion = 1;

    private readonly ConfigStore _configStore;
    private readonly NodeCommandDispatcher _dispatcher;
    private readonly ILogger<GatewayConnectionService> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IGatewayProfileStore? _profileStore;
    private readonly ISshTunnelManager? _sshTunnelManager;

    private CancellationTokenSource? _runCts;
    private Task? _runTask;
    private GatewayClient? _currentClient;
    private string? _activeTunnelProfileId;

    /// <summary>
    /// Per-runId channels for the <see cref="IChatEventStream"/> implementation.
    /// Subscribers add themselves in <see cref="WaitForRunAsync"/>, the current
    /// client's <see cref="GatewayClient.EventReceived"/> dispatches chat events
    /// into the matching channel. Surviving across reconnects just means
    /// subscribing to the new client's event; the per-run channels stay.
    /// </summary>
    private readonly ConcurrentDictionary<string, Channel<ChatEvent>> _chatRunChannels = new();

    public event EventHandler<GatewayConnectionStatus>? StatusChanged;

    /// <summary>Raised when the gateway broadcasts <c>device.pair.requested</c>.</summary>
    public event EventHandler<DevicePairRequestedEvent>? RequestReceived;

    /// <summary>Raised when the gateway broadcasts <c>device.pair.resolved</c>.</summary>
    public event EventHandler<DevicePairResolvedEvent>? RequestResolved;

    /// <summary>Raised when the gateway broadcasts <c>sessions.changed</c>.</summary>
    public event EventHandler<SessionsChangedEvent>? SessionsChanged;

    public GatewayConnectionService(
        ConfigStore configStore,
        NodeCommandDispatcher dispatcher,
        ILogger<GatewayConnectionService> logger,
        ILoggerFactory loggerFactory,
        IGatewayProfileStore? profileStore = null,
        ISshTunnelManager? sshTunnelManager = null)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _profileStore = profileStore;
        _sshTunnelManager = sshTunnelManager;
    }

    public GatewayConnectionStatus CurrentStatus { get; private set; } = GatewayConnectionStatus.Idle;

    /// <summary>
    /// <see cref="IAgentSender"/> implementation — forwards through whichever
    /// <see cref="GatewayClient"/> is currently connected. Returns a <c>NO_CLIENT</c>
    /// failure if the socket is down.
    /// </summary>
    public async Task<AgentSendResult> SendAsync(AgentInvocation invocation, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return AgentSendResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        var agent = new AgentClient(client);
        return await agent.SendAsync(invocation, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="IChatSender"/> implementation — Phase 3 Talk Mode uses this
    /// for the <c>chat.send</c> RPC.
    /// </summary>
    public async Task<ChatSendResult> SendAsync(ChatSendRequest request, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return ChatSendResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        var chat = new ChatClient(client);
        return await chat.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="ITalkSpeaker"/> — Phase 3 Talk Mode uses this for
    /// <c>talk.speak</c>, <c>talk.config</c>, and <c>talk.mode</c>.
    /// </summary>
    public async Task<TalkSpeakResult> SpeakAsync(TalkSpeakRequest request, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return TalkSpeakResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        var talk = new TalkClient(client);
        return await talk.SpeakAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TalkConfigResult> GetConfigAsync(CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return TalkConfigResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        var talk = new TalkClient(client);
        return await talk.GetConfigAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<TalkModeResult> SetModeAsync(TalkModeRequest request, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return new TalkModeResult { Ok = false, ErrorCode = "NO_CLIENT", ErrorMessage = "Gateway is not connected" };
        }
        var talk = new TalkClient(client);
        return await talk.SetModeAsync(request, cancellationToken).ConfigureAwait(false);
    }

    // ---- Phase 4: IPairingClient ------------------------------------------------

    public async Task<DevicePairListResult> ListAsync(CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return DevicePairListResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new PairingClient(client).ListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<DevicePairApproveResult> ApproveAsync(string requestId, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return DevicePairApproveResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new PairingClient(client).ApproveAsync(requestId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DevicePairOperationResult> RejectAsync(string requestId, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return DevicePairOperationResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new PairingClient(client).RejectAsync(requestId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<DevicePairOperationResult> RemoveAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return DevicePairOperationResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new PairingClient(client).RemoveAsync(deviceId, cancellationToken).ConfigureAwait(false);
    }

    // ---- Phase 4: IHealthClient ------------------------------------------------

    public async Task<HealthSnapshot> GetHealthAsync(bool probe = false, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return HealthSnapshot.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new HealthClient(client).GetHealthAsync(probe, cancellationToken).ConfigureAwait(false);
    }

    // ---- Phase 5: ICronClient ---------------------------------------------------

    public async Task<CronListResult> ListAsync(
        bool includeDisabled = true,
        int? limit = null,
        int? offset = null,
        string? query = null,
        CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return CronListResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new CronClient(client)
            .ListAsync(includeDisabled, limit, offset, query, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<CronOperationResult> AddAsync(CronJobCreate create, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return CronOperationResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new CronClient(client).AddAsync(create, cancellationToken).ConfigureAwait(false);
    }

    public async Task<CronOperationResult> UpdateAsync(string jobId, CronJobPatch patch, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return CronOperationResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new CronClient(client).UpdateAsync(jobId, patch, cancellationToken).ConfigureAwait(false);
    }

    async Task<CronOperationResult> ICronClient.RemoveAsync(string jobId, CancellationToken cancellationToken)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return CronOperationResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new CronClient(client).RemoveAsync(jobId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<CronOperationResult> RunAsync(string jobId, string mode = "force", CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return CronOperationResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new CronClient(client).RunAsync(jobId, mode, cancellationToken).ConfigureAwait(false);
    }

    // ---- Phase 5: ISessionsClient -----------------------------------------------

    async Task<SessionsListResult> ISessionsClient.ListAsync(
        int? limit,
        bool includeDerivedTitles,
        bool includeLastMessage,
        string? search,
        CancellationToken cancellationToken)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return SessionsListResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new SessionsClient(client)
            .ListAsync(limit, includeDerivedTitles, includeLastMessage, search, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<SessionsPreviewResult> PreviewAsync(
        IReadOnlyList<string> keys,
        int? limit = null,
        int? maxChars = null,
        CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return SessionsPreviewResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new SessionsClient(client)
            .PreviewAsync(keys, limit, maxChars, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<SessionsUsageSnapshot> GetUsageAsync(
        string? key = null,
        string? startDate = null,
        string? endDate = null,
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return SessionsUsageSnapshot.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new SessionsClient(client)
            .GetUsageAsync(key, startDate, endDate, limit, cancellationToken)
            .ConfigureAwait(false);
    }

    // ---- Phase 5: IChannelsClient -----------------------------------------------

    public async Task<ChannelsStatusSnapshot> GetStatusAsync(bool probe = false, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return ChannelsStatusSnapshot.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new ChannelsClient(client).GetStatusAsync(probe, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ChannelsLogoutResult> LogoutAsync(string channel, string? accountId = null, CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return ChannelsLogoutResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new ChannelsClient(client).LogoutAsync(channel, accountId, cancellationToken).ConfigureAwait(false);
    }

    // ---- Phase 13: IMemoryVaultClient ----------------------------------------

    public async Task<DreamDiaryResult> GetDreamDiaryAsync(CancellationToken cancellationToken = default)
    {
        var client = _currentClient;
        if (client is null || !client.IsConnected)
        {
            return DreamDiaryResult.Failure("NO_CLIENT", "Gateway is not connected");
        }
        return await new MemoryVaultClient(client).GetDreamDiaryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="IChatEventStream"/> — subscribes a run id to the live
    /// <c>chat</c> event stream. The subscription is wired on every reconnect
    /// by <see cref="RunAsync"/> so the consumer receives events regardless of
    /// which underlying client is currently live.
    /// </summary>
    public async IAsyncEnumerable<ChatEvent> WaitForRunAsync(
        string runId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var channel = Channel.CreateUnbounded<ChatEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });
        if (!_chatRunChannels.TryAdd(runId, channel))
        {
            throw new InvalidOperationException($"Already subscribed to runId {runId}");
        }

        try
        {
            await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return evt;
                if (evt.State is ChatEventState.Final or ChatEventState.Aborted or ChatEventState.Error)
                {
                    yield break;
                }
            }
        }
        finally
        {
            _chatRunChannels.TryRemove(runId, out _);
        }
    }

    private void OnClientEventReceived(object? sender, EventFrame evt)
    {
        switch (evt.Event)
        {
            case "chat":
                var chatEvent = TryParseChatEvent(evt.Payload);
                if (chatEvent is null) return;
                if (_chatRunChannels.TryGetValue(chatEvent.RunId, out var channel))
                {
                    channel.Writer.TryWrite(chatEvent);
                    if (chatEvent.State is ChatEventState.Final or ChatEventState.Aborted or ChatEventState.Error)
                    {
                        channel.Writer.TryComplete();
                    }
                }
                break;

            case DevicePairRequestedEvent.EventName:
                var requested = TryParsePairRequested(evt.Payload);
                if (requested is not null)
                {
                    try { RequestReceived?.Invoke(this, requested); }
                    catch (Exception ex) { _logger.LogWarning(ex, "RequestReceived subscriber threw"); }
                }
                break;

            case DevicePairResolvedEvent.EventName:
                var resolved = TryParsePairResolved(evt.Payload);
                if (resolved is not null)
                {
                    try { RequestResolved?.Invoke(this, resolved); }
                    catch (Exception ex) { _logger.LogWarning(ex, "RequestResolved subscriber threw"); }
                }
                break;

            case SessionsChangedEvent.EventName:
                var sessionsChanged = TryParseSessionsChanged(evt.Payload);
                if (sessionsChanged is not null)
                {
                    try { SessionsChanged?.Invoke(this, sessionsChanged); }
                    catch (Exception ex) { _logger.LogWarning(ex, "SessionsChanged subscriber threw"); }
                }
                break;
        }
    }

    private static SessionsChangedEvent? TryParseSessionsChanged(JsonNode? payload)
    {
        if (payload is not JsonObject obj) return null;
        try
        {
            return new SessionsChangedEvent
            {
                Reason = obj["reason"]?.GetValue<string>(),
                SessionKey = obj["sessionKey"]?.GetValue<string>(),
                AgentId = obj["agentId"]?.GetValue<string>(),
                Ts = obj["ts"]?.GetValue<long>() ?? 0L,
            };
        }
        catch
        {
            return null;
        }
    }

    private static DevicePairRequestedEvent? TryParsePairRequested(JsonNode? payload)
    {
        if (payload is not JsonObject obj) return null;
        try
        {
            return new DevicePairRequestedEvent
            {
                RequestId = obj["requestId"]?.GetValue<string>() ?? string.Empty,
                DeviceId = obj["deviceId"]?.GetValue<string>() ?? string.Empty,
                PublicKey = obj["publicKey"]?.GetValue<string>() ?? string.Empty,
                DisplayName = obj["displayName"]?.GetValue<string>(),
                Platform = obj["platform"]?.GetValue<string>(),
                DeviceFamily = obj["deviceFamily"]?.GetValue<string>(),
                ClientId = obj["clientId"]?.GetValue<string>(),
                ClientMode = obj["clientMode"]?.GetValue<string>(),
                Role = obj["role"]?.GetValue<string>(),
                RemoteIp = obj["remoteIp"]?.GetValue<string>(),
                Silent = obj["silent"]?.GetValue<bool>() ?? false,
                IsRepair = obj["isRepair"]?.GetValue<bool>() ?? false,
                Ts = obj["ts"]?.GetValue<long>() ?? 0L,
            };
        }
        catch
        {
            return null;
        }
    }

    private static DevicePairResolvedEvent? TryParsePairResolved(JsonNode? payload)
    {
        if (payload is not JsonObject obj) return null;
        try
        {
            return new DevicePairResolvedEvent
            {
                RequestId = obj["requestId"]?.GetValue<string>() ?? string.Empty,
                DeviceId = obj["deviceId"]?.GetValue<string>() ?? string.Empty,
                Decision = obj["decision"]?.GetValue<string>() ?? "unknown",
                Ts = obj["ts"]?.GetValue<long>() ?? 0L,
            };
        }
        catch
        {
            return null;
        }
    }

    private static ChatEvent? TryParseChatEvent(JsonNode? payload)
    {
        if (payload is not JsonObject obj) return null;
        try
        {
            var stateString = obj["state"]?.GetValue<string>() ?? "final";
            var state = stateString switch
            {
                "delta" => ChatEventState.Delta,
                "final" => ChatEventState.Final,
                "aborted" => ChatEventState.Aborted,
                "error" => ChatEventState.Error,
                _ => ChatEventState.Error,
            };
            return new ChatEvent
            {
                RunId = obj["runId"]?.GetValue<string>() ?? string.Empty,
                SessionKey = obj["sessionKey"]?.GetValue<string>() ?? "main",
                Seq = obj["seq"]?.GetValue<long>() ?? 0L,
                State = state,
                Message = obj["message"]?.DeepClone(),
                ErrorMessage = obj["errorMessage"]?.GetValue<string>(),
                ErrorKind = obj["errorKind"]?.GetValue<string>(),
                StopReason = obj["stopReason"]?.GetValue<string>(),
            };
        }
        catch
        {
            return null;
        }
    }

    public Task StartAsync()
    {
        if (_runTask is not null)
        {
            return Task.CompletedTask;
        }
        _runCts = new CancellationTokenSource();
        _runTask = Task.Run(() => RunAsync(_runCts.Token));
        return Task.CompletedTask;
    }

    public void Stop()
    {
        try { _runCts?.Cancel(); } catch { }
        try { _currentClient?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2)); } catch { }
        try { _sshTunnelManager?.StopAsync().GetAwaiter().GetResult(); } catch { }
        _activeTunnelProfileId = null;
        _runCts = null;
        _runTask = null;
        SetStatus(GatewayConnectionStatus.Idle);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var reconnect = new ReconnectPolicy();

        while (!cancellationToken.IsCancellationRequested)
        {
            OpenClawConfig config;
            try
            {
                config = _configStore.Load();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load config, retrying");
                SetStatus(GatewayConnectionStatus.ConfigError);
                await Task.Delay(reconnect.NextDelay(), cancellationToken).ConfigureAwait(false);
                continue;
            }

            // Phase 9: if the active gateway profile is an SSH tunnel,
            // bring the tunnel up before we try to dial the gateway. The
            // dial target (127.0.0.1:LocalPort) was persisted on the
            // profile itself by the Phase 7 Add flow.
            await EnsureActiveTunnelAsync(cancellationToken).ConfigureAwait(false);

            var endpoint = BuildEndpoint(config);
            var options = new GatewayClientOptions
            {
                Endpoint = endpoint,
                TlsFingerprints = config.Gateway.TlsFingerprints,
                BearerToken = config.Gateway.Token,
                Reconnect = reconnect,
                Connect = BuildConnectParams(config),
            };

            var client = new GatewayClient(options, _loggerFactory.CreateLogger<GatewayClient>());
            var nodeId = EnsureDeviceId(config);
            var displayName = config.Node.DisplayName ?? Environment.MachineName;
            var version = typeof(GatewayConnectionService).Assembly.GetName().Version?.ToString() ?? "0.0.0";

            client.InboundRequestHandler = (request, ct) =>
                _dispatcher.HandleRequestAsync(request, nodeId, displayName, version, ct)
                    .ContinueWith(t => (ResponseFrame?)t.Result, ct, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            client.EventReceived += OnClientEventReceived;

            _currentClient = client;
            try
            {
                SetStatus(GatewayConnectionStatus.Connecting);
                await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
                SetStatus(GatewayConnectionStatus.Connected);
                reconnect.Reset();

                // Phase 11 fix: subscribe to sessions.changed broadcasts
                // so the Sessions window's live-refresh hook actually
                // receives events. The gateway only broadcasts to conn
                // ids that opt in via sessions.subscribe. Best-effort —
                // failure here does not kill the connection.
                try
                {
                    await new SessionsClient(client).SubscribeAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Phase 11: sessions.subscribe failed (non-fatal)");
                }

                // Block until the socket closes or cancellation is requested.
                while (!cancellationToken.IsCancellationRequested && client.IsConnected)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Gateway connection failed, will retry");
                SetStatus(GatewayConnectionStatus.Reconnecting);
            }
            finally
            {
                client.EventReceived -= OnClientEventReceived;
                await client.DisposeAsync().ConfigureAwait(false);
                _currentClient = null;
            }

            if (cancellationToken.IsCancellationRequested) break;
            await Task.Delay(reconnect.NextDelay(), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Phase 9: ensure the SSH tunnel for the currently active profile
    /// (if any) is running before dialing the gateway. Safe to call on
    /// every reconnect; only starts a new tunnel when the active profile
    /// id changes or the previous tunnel died.
    /// </summary>
    private async Task EnsureActiveTunnelAsync(CancellationToken cancellationToken)
    {
        if (_profileStore is null || _sshTunnelManager is null) return;
        GatewayProfile? active;
        try
        {
            active = _profileStore.GetActive();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Phase 9: could not read active profile");
            return;
        }

        // Not an SSH tunnel profile — make sure any prior tunnel is torn
        // down so switching from "ssh-tunnel" to "local" releases the
        // background process.
        if (active is null || active.Kind != GatewayProfileKinds.SshTunnel || active.SshTunnel is null)
        {
            if (_activeTunnelProfileId is not null)
            {
                try { await _sshTunnelManager.StopAsync(cancellationToken).ConfigureAwait(false); }
                catch (Exception ex) { _logger.LogWarning(ex, "Phase 9: failed to stop stale SSH tunnel"); }
                _activeTunnelProfileId = null;
            }
            return;
        }

        // Same profile and already Running — nothing to do. Otherwise
        // tear down the old one and launch a fresh tunnel for this
        // profile.
        var snapshot = _sshTunnelManager.GetSnapshot();
        if (_activeTunnelProfileId == active.Id && snapshot.State == SshTunnelState.Running)
        {
            return;
        }

        if (snapshot.State == SshTunnelState.Running || _activeTunnelProfileId is not null)
        {
            try { await _sshTunnelManager.StopAsync(cancellationToken).ConfigureAwait(false); }
            catch (Exception ex) { _logger.LogWarning(ex, "Phase 9: failed to stop prior SSH tunnel"); }
        }

        try
        {
            var startSnapshot = await _sshTunnelManager.StartAsync(active.SshTunnel, cancellationToken).ConfigureAwait(false);
            if (startSnapshot.State == SshTunnelState.Failed)
            {
                _logger.LogWarning(
                    "Phase 9: SSH tunnel for profile '{Profile}' failed to start: {Error}",
                    active.Name,
                    startSnapshot.LastError);
            }
            else
            {
                _activeTunnelProfileId = active.Id;
                // Give the local forward a moment to bind before the
                // WebSocket dial happens in the caller.
                await Task.Delay(TimeSpan.FromMilliseconds(750), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Phase 9: SSH tunnel start threw");
        }
    }

    private static Uri BuildEndpoint(OpenClawConfig config)
    {
        var scheme = config.Gateway.Tls ? "wss" : "ws";
        var builder = new UriBuilder(scheme, config.Gateway.Host, config.Gateway.Port, "/");
        return builder.Uri;
    }

    private static ConnectParams BuildConnectParams(OpenClawConfig config)
    {
        var clientId = config.Node.DeviceId ?? Guid.NewGuid().ToString("N");
        return new ConnectParams
        {
            MinProtocol = MinProtocolVersion,
            MaxProtocol = MaxProtocolVersion,
            Client = new ConnectClientInfo
            {
                Id = clientId,
                DisplayName = config.Node.DisplayName ?? Environment.MachineName,
                Version = typeof(GatewayConnectionService).Assembly.GetName().Version?.ToString() ?? "0.0.0",
                Platform = "windows",
                DeviceFamily = "desktop",
                Mode = "node",
                InstanceId = Environment.MachineName,
            },
            Role = "node",
            Auth = !string.IsNullOrEmpty(config.Gateway.Token) || !string.IsNullOrEmpty(config.Gateway.Password)
                ? new ConnectAuthInfo { Token = config.Gateway.Token, Password = config.Gateway.Password }
                : null,
            Locale = System.Globalization.CultureInfo.CurrentCulture.Name,
            UserAgent = $"OpenClaw-Windows/{typeof(GatewayConnectionService).Assembly.GetName().Version}",
        };
    }

    private string EnsureDeviceId(OpenClawConfig config)
    {
        if (!string.IsNullOrEmpty(config.Node.DeviceId))
        {
            return config.Node.DeviceId!;
        }

        var newId = Guid.NewGuid().ToString("N");
        config.Node.DeviceId = newId;
        try
        {
            _configStore.Save(config);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist new device id; using ephemeral value");
        }
        return newId;
    }

    private void SetStatus(GatewayConnectionStatus status)
    {
        if (CurrentStatus == status) return;
        CurrentStatus = status;
        try
        {
            StatusChanged?.Invoke(this, status);
        }
        catch
        {
            // UI subscribers must not break the connection loop.
        }
    }
}

public enum GatewayConnectionStatus
{
    Idle,
    Connecting,
    Connected,
    Reconnecting,
    ConfigError,
}
