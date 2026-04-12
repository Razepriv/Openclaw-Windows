using System.Text.Json.Nodes;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Core.Node;

/// <summary>
/// A single node capability implementation. One handler per command name
/// (for example <c>system.run</c>, <c>camera.snap</c>, <c>clipboard.get</c>).
/// Handlers must be safe to call concurrently from multiple threads.
/// </summary>
public interface INodeCommandHandler
{
    /// <summary>Canonical command name, e.g. <c>system.run</c>.</summary>
    string Command { get; }

    /// <summary>
    /// Static descriptor reported via <c>node.describe</c> to the gateway.
    /// </summary>
    NodeCommandDescriptor Descriptor { get; }

    /// <summary>
    /// Execute the command. Implementations should never throw — map any
    /// failure to a <see cref="NodeInvokeResult.Failure"/> envelope.
    /// </summary>
    Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken);
}
