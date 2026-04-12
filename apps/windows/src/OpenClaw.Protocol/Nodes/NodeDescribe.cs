using System.Text.Json.Serialization;

namespace OpenClaw.Protocol.Nodes;

/// <summary>
/// Result of <c>node.describe</c>: the static capability catalog a node exposes
/// to its gateway. The gateway uses this to gate <c>node.invoke</c> requests.
/// </summary>
public sealed class NodeDescribeResult
{
    [JsonPropertyName("nodeId")]
    public required string NodeId { get; init; }

    [JsonPropertyName("platform")]
    public required string Platform { get; init; }

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("commands")]
    public required IReadOnlyList<NodeCommandDescriptor> Commands { get; init; }

    [JsonPropertyName("permissions")]
    public IReadOnlyDictionary<string, NodePermissionState>? Permissions { get; init; }
}

/// <summary>
/// Describes a single node capability the gateway can call via <c>node.invoke</c>.
/// </summary>
public sealed class NodeCommandDescriptor
{
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>True if this command requires user interaction/visibility at invoke time.</summary>
    [JsonPropertyName("interactive")]
    public bool Interactive { get; init; }

    /// <summary>Capabilities this command depends on (e.g. <c>camera</c>, <c>screenRecording</c>).</summary>
    [JsonPropertyName("requires")]
    public IReadOnlyList<string>? Requires { get; init; }
}

/// <summary>
/// Status of an OS-level permission gate.
/// </summary>
public enum NodePermissionState
{
    Unknown,
    NotDetermined,
    Granted,
    Denied,
    Restricted,
}
