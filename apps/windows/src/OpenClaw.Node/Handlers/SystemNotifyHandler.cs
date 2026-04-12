using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>system.notify</c> — show a Windows notification. Uses a lightweight
/// Shell_NotifyIcon balloon-tip path with NIM_ADD/NIM_MODIFY/NIM_DELETE via
/// the existing tray icon when available, or raises a
/// <see cref="NotifyRequested"/> event that the tray app can hook directly.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemNotifyHandler : INodeCommandHandler
{
    public string Command => "system.notify";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "system.notify",
        Description = "Display a Windows notification (toast/balloon).",
        Interactive = false,
    };

    /// <summary>
    /// Raised on every invoke. The tray app subscribes and forwards to its
    /// <c>TaskbarIcon</c> to show a real Windows notification.
    /// </summary>
    public event EventHandler<NotifyEventArgs>? NotifyRequested;

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        NotifyParams? p;
        try
        {
            p = parameters?.Deserialize<NotifyParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid system.notify params: {ex.Message}"));
        }

        if (p is null || string.IsNullOrWhiteSpace(p.Title))
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", "system.notify requires a title"));
        }

        var args = new NotifyEventArgs(p.Title!, p.Body ?? string.Empty, p.Kind ?? "info");
        try
        {
            NotifyRequested?.Invoke(this, args);
        }
        catch
        {
            // A UI handler failure should not surface as a protocol error; the caller
            // just wanted the notification to try. Fall through to success.
        }

        var payload = JsonSerializer.SerializeToNode(new { shown = args.Handled }, ProtocolJson.Options);
        return Task.FromResult(NodeInvokeResult.Success(payload));
    }

    private sealed class NotifyParams
    {
        [System.Text.Json.Serialization.JsonPropertyName("title")]
        public string? Title { get; init; }

        [System.Text.Json.Serialization.JsonPropertyName("body")]
        public string? Body { get; init; }

        /// <summary>One of <c>info</c>, <c>warning</c>, <c>error</c>.</summary>
        [System.Text.Json.Serialization.JsonPropertyName("kind")]
        public string? Kind { get; init; }
    }
}

public sealed class NotifyEventArgs : EventArgs
{
    public NotifyEventArgs(string title, string body, string kind)
    {
        Title = title;
        Body = body;
        Kind = kind;
    }

    public string Title { get; }
    public string Body { get; }
    public string Kind { get; }

    /// <summary>Set to true by a subscriber that actually showed the notification.</summary>
    public bool Handled { get; set; }
}
