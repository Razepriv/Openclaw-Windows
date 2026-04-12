using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Frames;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Core.Node;

/// <summary>
/// Routes inbound <c>node.invoke</c> requests from the gateway to registered
/// <see cref="INodeCommandHandler"/> instances and answers <c>node.describe</c>
/// with the handler catalog.
/// </summary>
public sealed class NodeCommandDispatcher
{
    private readonly Dictionary<string, INodeCommandHandler> _handlers;
    private readonly ILogger<NodeCommandDispatcher> _logger;

    public NodeCommandDispatcher(
        IEnumerable<INodeCommandHandler> handlers,
        ILogger<NodeCommandDispatcher>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        _logger = logger ?? NullLogger<NodeCommandDispatcher>.Instance;
        _handlers = new Dictionary<string, INodeCommandHandler>(StringComparer.Ordinal);
        foreach (var handler in handlers)
        {
            if (!_handlers.TryAdd(handler.Command, handler))
            {
                throw new InvalidOperationException(
                    $"Duplicate node command handler registered: {handler.Command}");
            }
        }
    }

    /// <summary>Number of registered handlers.</summary>
    public int Count => _handlers.Count;

    /// <summary>Ordered list of all registered command names.</summary>
    public IReadOnlyList<string> CommandNames =>
        _handlers.Keys.OrderBy(s => s, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Build the static <c>node.describe</c> result advertising every registered handler.
    /// </summary>
    public NodeDescribeResult BuildDescribeResult(string nodeId, string displayName, string version)
    {
        return new NodeDescribeResult
        {
            NodeId = nodeId,
            Platform = "windows",
            DisplayName = displayName,
            Version = version,
            Commands = _handlers.Values
                .OrderBy(h => h.Command, StringComparer.Ordinal)
                .Select(h => h.Descriptor)
                .ToList(),
        };
    }

    /// <summary>
    /// Entry point used by the gateway client's inbound request handler.
    /// Recognizes <c>node.invoke</c> (routed to a handler) and <c>node.describe</c>
    /// (answered from the catalog). Unknown methods return an <c>UNHANDLED</c> error.
    /// </summary>
    public async Task<ResponseFrame> HandleRequestAsync(
        RequestFrame request,
        string nodeId,
        string displayName,
        string version,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.Method switch
        {
            "node.describe" => DescribeResponse(request.Id, nodeId, displayName, version),
            "node.invoke" => await InvokeAsync(request, cancellationToken).ConfigureAwait(false),
            _ => UnhandledResponse(request),
        };
    }

    private ResponseFrame DescribeResponse(string id, string nodeId, string displayName, string version)
    {
        var result = BuildDescribeResult(nodeId, displayName, version);
        var payload = JsonSerializer.SerializeToNode(result, ProtocolJson.Options);
        return new ResponseFrame { Id = id, Ok = true, Payload = payload };
    }

    private async Task<ResponseFrame> InvokeAsync(RequestFrame request, CancellationToken cancellationToken)
    {
        NodeInvokeParams? invoke;
        try
        {
            invoke = request.Params?.Deserialize<NodeInvokeParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return ErrorResponse(request.Id, "BAD_PARAMS", $"Invalid node.invoke params: {ex.Message}");
        }

        if (invoke is null || string.IsNullOrEmpty(invoke.Command))
        {
            return ErrorResponse(request.Id, "BAD_PARAMS", "node.invoke requires a command field");
        }

        if (!_handlers.TryGetValue(invoke.Command, out var handler))
        {
            return ErrorResponse(request.Id, "UNKNOWN_COMMAND", $"No handler for command {invoke.Command}");
        }

        var context = new NodeCommandContext
        {
            RequestId = invoke.RequestId ?? request.Id,
        };

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (invoke.TimeoutMs is int ms && ms > 0)
        {
            timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(ms));
        }

        NodeInvokeResult result;
        try
        {
            result = await handler.HandleAsync(invoke.Params, context, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            result = NodeInvokeResult.Failure("TIMEOUT", $"Command {invoke.Command} timed out");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Handler for {Command} threw", invoke.Command);
            result = NodeInvokeResult.Failure("HANDLER_EXCEPTION", ex.Message);
        }

        var payload = JsonSerializer.SerializeToNode(result, ProtocolJson.Options);
        return new ResponseFrame { Id = request.Id, Ok = result.Ok, Payload = payload };
    }

    private static ResponseFrame UnhandledResponse(RequestFrame request)
        => ErrorResponse(request.Id, "UNHANDLED", $"Node does not handle method {request.Method}");

    private static ResponseFrame ErrorResponse(string id, string code, string message)
        => new()
        {
            Id = id,
            Ok = false,
            Error = new ErrorShape { Code = code, Message = message },
        };
}
