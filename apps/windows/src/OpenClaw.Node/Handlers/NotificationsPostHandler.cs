using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>notifications.post</c> — alias for <see cref="SystemNotifyHandler"/> that the
/// OpenClaw gateway uses interchangeably with <c>system.notify</c>. Delegates to
/// the same <see cref="SystemNotifyHandler.NotifyRequested"/> event so the UI host
/// only has to subscribe once.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NotificationsPostHandler : INodeCommandHandler
{
    private readonly SystemNotifyHandler _inner;

    public NotificationsPostHandler(SystemNotifyHandler inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    public string Command => "notifications.post";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "notifications.post",
        Description = "Post a Windows notification (alias for system.notify).",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
        => _inner.HandleAsync(parameters, context, cancellationToken);
}
