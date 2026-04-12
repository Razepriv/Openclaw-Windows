using System.Collections.Concurrent;
using System.Net.Security;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// Async WebSocket client speaking the OpenClaw gateway wire protocol
/// (see <c>src/gateway/protocol/schema/frames.ts</c>). Handles the initial
/// <c>connect</c> handshake, req/res multiplexing, inbound request dispatch,
/// and server-sent events.
/// </summary>
public sealed class GatewayClient : IAsyncDisposable
{
    private readonly GatewayClientOptions _options;
    private readonly ILogger<GatewayClient> _logger;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<ResponseFrame>> _pending = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private ClientWebSocket? _socket;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;
    private HelloOk? _helloOk;
    private int _disposed;

    public GatewayClient(GatewayClientOptions options, ILogger<GatewayClient>? logger = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? NullLogger<GatewayClient>.Instance;
    }

    /// <summary>Fired when a server-pushed <c>event</c> frame arrives.</summary>
    public event EventHandler<EventFrame>? EventReceived;

    /// <summary>
    /// Invoked for every inbound <c>req</c> frame. The handler must return a
    /// populated <see cref="ResponseFrame"/>; if null, a generic error is sent back.
    /// </summary>
    public Func<RequestFrame, CancellationToken, Task<ResponseFrame?>>? InboundRequestHandler { get; set; }

    /// <summary>Cached hello-ok payload after a successful handshake. Null until connected.</summary>
    public HelloOk? HelloOk => _helloOk;

    public bool IsConnected => _socket is { State: WebSocketState.Open };

    /// <summary>
    /// Connect, send <c>connect</c>, await <c>hello-ok</c>, then start the receive loop.
    /// Throws <see cref="GatewayHandshakeException"/> on protocol or timeout failures.
    /// </summary>
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_socket is not null) throw new InvalidOperationException("GatewayClient is already connected.");

        var socket = new ClientWebSocket();
        if (!string.IsNullOrEmpty(_options.BearerToken))
        {
            socket.Options.SetRequestHeader("Authorization", $"Bearer {_options.BearerToken}");
        }
        ApplyTlsPinning(socket);

        try
        {
            _logger.LogInformation("Dialing gateway {Endpoint}", _options.Endpoint);
            await socket.ConnectAsync(_options.Endpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            socket.Dispose();
            throw new GatewayHandshakeException($"WebSocket connect failed: {ex.Message}", ex);
        }

        _socket = socket;
        _receiveCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _receiveTask = Task.Run(() => ReceiveLoopAsync(_receiveCts.Token), CancellationToken.None);

        try
        {
            _helloOk = await PerformHandshakeAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Handshake complete, server version {Version}, connId {ConnId}",
                _helloOk.Server.Version, _helloOk.Server.ConnId);
            _options.Reconnect?.Reset();
        }
        catch
        {
            await CloseSocketAsync(WebSocketCloseStatus.ProtocolError, "handshake failed").ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Send a request and wait for its correlated <c>res</c> frame. The returned
    /// <see cref="ResponseFrame.Ok"/> flag indicates success; read <see cref="ResponseFrame.Error"/>
    /// for the typed error shape on failure.
    /// </summary>
    public async Task<ResponseFrame> RequestAsync(
        string method,
        JsonNode? parameters,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        if (_socket is null) throw new InvalidOperationException("GatewayClient is not connected.");

        var id = Guid.NewGuid().ToString("N");
        var frame = new RequestFrame { Id = id, Method = method, Params = parameters };
        var tcs = new TaskCompletionSource<ResponseFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, tcs))
        {
            throw new InvalidOperationException($"Request id collision: {id}");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout ?? _options.DefaultRequestTimeout);

        try
        {
            await SendFrameAsync(frame, linked.Token).ConfigureAwait(false);
            await using var registration = linked.Token.Register(static state =>
            {
                var (tcs, id, self) = ((TaskCompletionSource<ResponseFrame>, string, GatewayClient))state!;
                if (self._pending.TryRemove(id, out _))
                {
                    tcs.TrySetCanceled();
                }
            }, (tcs, id, this)).ConfigureAwait(false);
            return await tcs.Task.ConfigureAwait(false);
        }
        catch
        {
            _pending.TryRemove(id, out _);
            throw;
        }
    }

    /// <summary>
    /// Send a fire-and-forget response frame. Used by inbound request handlers
    /// that want to acknowledge out-of-band instead of returning from the handler.
    /// </summary>
    public Task SendAsync(GatewayFrame frame, CancellationToken cancellationToken = default)
        => SendFrameAsync(frame, cancellationToken);

    /// <summary>
    /// Initiate a graceful close of the socket. Safe to call multiple times.
    /// </summary>
    public async Task CloseAsync(string reason = "client close")
    {
        await CloseSocketAsync(WebSocketCloseStatus.NormalClosure, reason).ConfigureAwait(false);
    }

    private async Task<HelloOk> PerformHandshakeAsync(CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_options.HandshakeTimeout);

        var paramsNode = JsonSerializer.SerializeToNode(_options.Connect, ProtocolJson.Options);
        ResponseFrame response;
        try
        {
            response = await RequestAsync("connect", paramsNode, _options.HandshakeTimeout, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GatewayHandshakeException($"Handshake timed out after {_options.HandshakeTimeout.TotalSeconds:F0}s");
        }

        if (!response.Ok || response.Payload is null)
        {
            var code = response.Error?.Code ?? "UNKNOWN";
            var msg = response.Error?.Message ?? "connect failed with no error payload";
            throw new GatewayHandshakeException($"Gateway rejected connect: {code}: {msg}");
        }

        var hello = response.Payload.Deserialize<HelloOk>(ProtocolJson.Options);
        if (hello is null || hello.Type != HelloOk.TypeLiteral)
        {
            throw new GatewayHandshakeException("connect returned a payload that is not a hello-ok object");
        }
        return hello;
    }

    private async Task SendFrameAsync(GatewayFrame frame, CancellationToken cancellationToken)
    {
        if (_socket is null) throw new InvalidOperationException("GatewayClient is not connected.");

        var json = frame.Serialize();
        var bytes = Encoding.UTF8.GetBytes(json);

        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_socket.State != WebSocketState.Open)
            {
                throw new InvalidOperationException($"Cannot send: socket state is {_socket.State}");
            }
            await _socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var socket = _socket!;
        var buffer = new byte[_options.ReceiveBufferSize];
        using var message = new MemoryStream();

        try
        {
            while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                message.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        _logger.LogInformation("Gateway sent close: {Status} {Description}",
                            result.CloseStatus, result.CloseStatusDescription);
                        FailAllPending(new IOException($"Socket closed: {result.CloseStatus}"));
                        return;
                    }
                    message.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                if (message.Length == 0) continue;
                var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                DispatchFrame(text);
            }
        }
        catch (OperationCanceledException) { /* normal shutdown */ }
        catch (WebSocketException ex)
        {
            _logger.LogWarning(ex, "Receive loop aborted");
            FailAllPending(ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Receive loop unhandled exception");
            FailAllPending(ex);
        }
    }

    private void DispatchFrame(string json)
    {
        GatewayFrame? frame;
        try
        {
            frame = GatewayFrame.Parse(json);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse frame: {Json}", json);
            return;
        }

        if (frame is null)
        {
            _logger.LogWarning("Dropped unrecognized frame: {Json}", json);
            return;
        }

        switch (frame)
        {
            case ResponseFrame res:
                if (_pending.TryRemove(res.Id, out var tcs))
                {
                    tcs.TrySetResult(res);
                }
                else
                {
                    _logger.LogWarning("Received response for unknown id {Id}", res.Id);
                }
                break;

            case EventFrame evt:
                try
                {
                    EventReceived?.Invoke(this, evt);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "EventReceived handler threw for event {Event}", evt.Event);
                }
                break;

            case RequestFrame req:
                _ = HandleInboundRequestAsync(req);
                break;
        }
    }

    private async Task HandleInboundRequestAsync(RequestFrame req)
    {
        var handler = InboundRequestHandler;
        ResponseFrame response;
        if (handler is null)
        {
            response = new ResponseFrame
            {
                Id = req.Id,
                Ok = false,
                Error = new ErrorShape { Code = "UNHANDLED", Message = $"No handler for method {req.Method}" },
            };
        }
        else
        {
            try
            {
                var result = await handler(req, _receiveCts?.Token ?? CancellationToken.None).ConfigureAwait(false);
                response = result ?? new ResponseFrame
                {
                    Id = req.Id,
                    Ok = false,
                    Error = new ErrorShape { Code = "NO_RESPONSE", Message = "Handler returned null" },
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Inbound handler threw for method {Method}", req.Method);
                response = new ResponseFrame
                {
                    Id = req.Id,
                    Ok = false,
                    Error = new ErrorShape { Code = "HANDLER_EXCEPTION", Message = ex.Message },
                };
            }
        }

        try
        {
            await SendFrameAsync(response, _receiveCts?.Token ?? CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send response for inbound request {Id}", req.Id);
        }
    }

    private void FailAllPending(Exception ex)
    {
        foreach (var kv in _pending)
        {
            if (_pending.TryRemove(kv.Key, out var tcs))
            {
                tcs.TrySetException(ex);
            }
        }
    }

    private void ApplyTlsPinning(ClientWebSocket socket)
    {
        if (_options.TlsFingerprints.Count == 0) return;
        socket.Options.RemoteCertificateValidationCallback = (sender, cert, chain, errors) =>
        {
            if (cert is null) return false;
            return TlsFingerprint.Matches(cert, _options.TlsFingerprints);
        };
    }

    private async Task CloseSocketAsync(WebSocketCloseStatus status, string reason)
    {
        var socket = _socket;
        _socket = null;

        if (socket is null) return;
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await socket.CloseAsync(status, reason, cts.Token).ConfigureAwait(false);
            }
        }
        catch { /* best-effort */ }
        finally
        {
            socket.Dispose();
        }

        FailAllPending(new IOException($"Socket closed: {reason}"));

        var rcts = _receiveCts;
        _receiveCts = null;
        if (rcts is not null)
        {
            try { rcts.Cancel(); } catch { }
            rcts.Dispose();
        }

        var rtask = _receiveTask;
        _receiveTask = null;
        if (rtask is not null)
        {
            try { await rtask.ConfigureAwait(false); } catch { }
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            await CloseSocketAsync(WebSocketCloseStatus.NormalClosure, "disposed").ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Dispose();
        }
    }
}

/// <summary>
/// Thrown when the gateway handshake (connect → hello-ok) fails or times out.
/// </summary>
public sealed class GatewayHandshakeException : Exception
{
    public GatewayHandshakeException(string message) : base(message) { }
    public GatewayHandshakeException(string message, Exception innerException) : base(message, innerException) { }
}
