using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Canvas;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>canvas.present</c> — show the Canvas window and optionally navigate it.
/// All Canvas handlers delegate to an injected <see cref="ICanvasHost"/>,
/// which the Tray layer implements on top of the WPF WebView2 window.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class CanvasPresentHandler : INodeCommandHandler
{
    private readonly ICanvasHost _host;
    private readonly CanvasConfig _config;
    private readonly ILogger<CanvasPresentHandler> _logger;

    public CanvasPresentHandler(ICanvasHost host, CanvasConfig config, ILogger<CanvasPresentHandler>? logger = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _logger = logger ?? NullLogger<CanvasPresentHandler>.Instance;
    }

    public string Command => CanvasCommands.Present;

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = CanvasCommands.Present,
        Description = "Show the Canvas window and optionally navigate to a URL.",
        Interactive = false,
        Requires = new[] { "canvas" },
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        CanvasPresentParams? p;
        try
        {
            p = parameters?.Deserialize<CanvasPresentParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid canvas.present params: {ex.Message}");
        }

        Uri? target = null;
        if (!string.IsNullOrWhiteSpace(p?.Url))
        {
            if (!Uri.TryCreate(p!.Url, UriKind.Absolute, out target))
            {
                return NodeInvokeResult.Failure("BAD_URL", "canvas.present url is not a valid absolute URL");
            }
            if (!_config.IsUrlAllowed(target))
            {
                return NodeInvokeResult.Failure("URL_BLOCKED", $"url {target} is not in the canvas allow-list");
            }
        }
        else if (!string.IsNullOrWhiteSpace(_config.HomeUrl))
        {
            Uri.TryCreate(_config.HomeUrl, UriKind.Absolute, out target);
        }

        try
        {
            await _host.PresentAsync(target, cancellationToken).ConfigureAwait(false);
            return NodeInvokeResult.Success(JsonNode.Parse($$"""{"visible":true,"url":{{JsonValue.Create(target?.ToString())?.ToJsonString() ?? "null"}}}"""));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "canvas.present failed");
            return NodeInvokeResult.Failure("PRESENT_FAILED", ex.Message);
        }
    }

    private sealed class CanvasPresentParams
    {
        [System.Text.Json.Serialization.JsonPropertyName("url")]
        public string? Url { get; init; }
    }
}

/// <summary><c>canvas.hide</c> — hide the window without destroying state.</summary>
[SupportedOSPlatform("windows")]
public sealed class CanvasHideHandler : INodeCommandHandler
{
    private readonly ICanvasHost _host;
    private readonly ILogger<CanvasHideHandler> _logger;

    public CanvasHideHandler(ICanvasHost host, ILogger<CanvasHideHandler>? logger = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _logger = logger ?? NullLogger<CanvasHideHandler>.Instance;
    }

    public string Command => CanvasCommands.Hide;

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = CanvasCommands.Hide,
        Description = "Hide the Canvas window (state preserved).",
        Interactive = false,
        Requires = new[] { "canvas" },
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            await _host.HideAsync(cancellationToken).ConfigureAwait(false);
            return NodeInvokeResult.Success(JsonNode.Parse("""{"visible":false}"""));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "canvas.hide failed");
            return NodeInvokeResult.Failure("HIDE_FAILED", ex.Message);
        }
    }
}

/// <summary><c>canvas.navigate</c> — navigate the WebView2 to a URL.</summary>
[SupportedOSPlatform("windows")]
public sealed class CanvasNavigateHandler : INodeCommandHandler
{
    private readonly ICanvasHost _host;
    private readonly CanvasConfig _config;
    private readonly ILogger<CanvasNavigateHandler> _logger;

    public CanvasNavigateHandler(ICanvasHost host, CanvasConfig config, ILogger<CanvasNavigateHandler>? logger = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _logger = logger ?? NullLogger<CanvasNavigateHandler>.Instance;
    }

    public string Command => CanvasCommands.Navigate;

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = CanvasCommands.Navigate,
        Description = "Navigate the Canvas WebView2 to a URL.",
        Interactive = false,
        Requires = new[] { "canvas" },
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        CanvasNavigateParams? p;
        try
        {
            p = parameters?.Deserialize<CanvasNavigateParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid canvas.navigate params: {ex.Message}");
        }

        if (p is null || string.IsNullOrWhiteSpace(p.Url))
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", "canvas.navigate requires a url");
        }
        if (!Uri.TryCreate(p.Url, UriKind.Absolute, out var uri))
        {
            return NodeInvokeResult.Failure("BAD_URL", "canvas.navigate url is not a valid absolute URL");
        }
        if (!_config.IsUrlAllowed(uri))
        {
            return NodeInvokeResult.Failure("URL_BLOCKED", $"url {uri} is not in the canvas allow-list");
        }

        try
        {
            await _host.NavigateAsync(uri, cancellationToken).ConfigureAwait(false);
            return NodeInvokeResult.Success(JsonNode.Parse($$"""{"url":{{JsonValue.Create(uri.ToString())!.ToJsonString()}}}"""));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "canvas.navigate failed");
            return NodeInvokeResult.Failure("NAVIGATE_FAILED", ex.Message);
        }
    }

    private sealed class CanvasNavigateParams
    {
        [System.Text.Json.Serialization.JsonPropertyName("url")]
        public string? Url { get; init; }
    }
}

/// <summary><c>canvas.eval</c> — run JS in the Canvas WebView2 and return the result.</summary>
[SupportedOSPlatform("windows")]
public sealed class CanvasEvalHandler : INodeCommandHandler
{
    private readonly ICanvasHost _host;
    private readonly ILogger<CanvasEvalHandler> _logger;

    public CanvasEvalHandler(ICanvasHost host, ILogger<CanvasEvalHandler>? logger = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _logger = logger ?? NullLogger<CanvasEvalHandler>.Instance;
    }

    public string Command => CanvasCommands.Eval;

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = CanvasCommands.Eval,
        Description = "Execute JavaScript inside the Canvas WebView2 and return the result as a JSON string.",
        Interactive = false,
        Requires = new[] { "canvas" },
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        CanvasEvalParams? p;
        try
        {
            p = parameters?.Deserialize<CanvasEvalParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid canvas.eval params: {ex.Message}");
        }

        if (p is null || string.IsNullOrWhiteSpace(p.Script))
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", "canvas.eval requires a non-empty script");
        }

        try
        {
            var result = await _host.EvalAsync(p.Script, cancellationToken).ConfigureAwait(false);
            // Always returned as a JSON-encoded string by WebView2.
            var payload = new JsonObject { ["result"] = result };
            return NodeInvokeResult.Success(payload);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "canvas.eval failed");
            return NodeInvokeResult.Failure("EVAL_FAILED", ex.Message);
        }
    }

    private sealed class CanvasEvalParams
    {
        [System.Text.Json.Serialization.JsonPropertyName("script")]
        public string? Script { get; init; }
    }
}

/// <summary><c>canvas.snapshot</c> — capture a PNG of the current Canvas content.</summary>
[SupportedOSPlatform("windows")]
public sealed class CanvasSnapshotHandler : INodeCommandHandler
{
    private readonly ICanvasHost _host;
    private readonly ILogger<CanvasSnapshotHandler> _logger;

    public CanvasSnapshotHandler(ICanvasHost host, ILogger<CanvasSnapshotHandler>? logger = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _logger = logger ?? NullLogger<CanvasSnapshotHandler>.Instance;
    }

    public string Command => CanvasCommands.Snapshot;

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = CanvasCommands.Snapshot,
        Description = "Capture a PNG screenshot of the current Canvas content.",
        Interactive = false,
        Requires = new[] { "canvas" },
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var png = await _host.SnapshotAsync(cancellationToken).ConfigureAwait(false);
            var payload = new JsonObject
            {
                ["format"] = "png",
                ["base64"] = Convert.ToBase64String(png),
                ["sizeBytes"] = png.Length,
            };
            return NodeInvokeResult.Success(payload);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "canvas.snapshot failed");
            return NodeInvokeResult.Failure("SNAPSHOT_FAILED", ex.Message);
        }
    }
}
