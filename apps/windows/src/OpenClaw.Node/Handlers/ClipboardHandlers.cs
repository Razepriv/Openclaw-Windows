using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>clipboard.get</c> — read the current Windows clipboard text.
/// The actual STA-bound clipboard access is delegated to the provided
/// <see cref="IClipboardService"/>, letting the WPF host run it on the UI thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ClipboardGetHandler : INodeCommandHandler
{
    private readonly IClipboardService _clipboard;

    public ClipboardGetHandler(IClipboardService clipboard)
    {
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
    }

    public string Command => "clipboard.get";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "clipboard.get",
        Description = "Read the current Windows clipboard text.",
        Interactive = false,
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var text = await _clipboard.GetTextAsync(cancellationToken).ConfigureAwait(false);
            var payload = JsonSerializer.SerializeToNode(new { text }, ProtocolJson.Options);
            return NodeInvokeResult.Success(payload);
        }
        catch (Exception ex)
        {
            return NodeInvokeResult.Failure("CLIPBOARD_READ", ex.Message);
        }
    }
}

/// <summary>
/// <c>clipboard.set</c> — overwrite the Windows clipboard text.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ClipboardSetHandler : INodeCommandHandler
{
    private readonly IClipboardService _clipboard;

    public ClipboardSetHandler(IClipboardService clipboard)
    {
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
    }

    public string Command => "clipboard.set";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "clipboard.set",
        Description = "Overwrite the Windows clipboard with a text value.",
        Interactive = false,
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        ClipboardSetParams? p;
        try
        {
            p = parameters?.Deserialize<ClipboardSetParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid clipboard.set params: {ex.Message}");
        }

        if (p is null)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", "clipboard.set requires a params object");
        }

        try
        {
            await _clipboard.SetTextAsync(p.Text ?? string.Empty, cancellationToken).ConfigureAwait(false);
            return NodeInvokeResult.Success(JsonNode.Parse("{\"ok\":true}"));
        }
        catch (Exception ex)
        {
            return NodeInvokeResult.Failure("CLIPBOARD_WRITE", ex.Message);
        }
    }

    private sealed class ClipboardSetParams
    {
        [System.Text.Json.Serialization.JsonPropertyName("text")]
        public string? Text { get; init; }
    }
}

/// <summary>
/// STA-bound clipboard access. Implemented in the WPF host by marshaling to the UI thread.
/// </summary>
public interface IClipboardService
{
    Task<string> GetTextAsync(CancellationToken cancellationToken);
    Task SetTextAsync(string text, CancellationToken cancellationToken);
}
