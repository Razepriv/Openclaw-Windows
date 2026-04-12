using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>screen.snap</c> — capture a single full-desktop screenshot and return it as
/// a base64 PNG/JPEG payload. This is the Windows equivalent of the macOS node's
/// <c>screen.record</c> still-frame path.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ScreenSnapHandler : INodeCommandHandler
{
    public string Command => "screen.snap";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "screen.snap",
        Description = "Capture a full-desktop screenshot and return it as base64 PNG/JPEG.",
        Interactive = false,
        Requires = new[] { "screen" },
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        ScreenSnapParams? p;
        try
        {
            p = parameters?.Deserialize<ScreenSnapParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid screen.snap params: {ex.Message}"));
        }

        try
        {
            // SystemInformation.VirtualScreen needs System.Windows.Forms. Fall back to
            // the primary screen via P/Invoke-free APIs on System.Drawing.Common.
            var virt = GetVirtualScreenBounds();
            using var bitmap = new Bitmap(virt.Width, virt.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen(virt.X, virt.Y, 0, 0, virt.Size, CopyPixelOperation.SourceCopy);
            }

            using var stream = new MemoryStream();
            var format = (p?.Format ?? "png").ToLowerInvariant();
            ImageFormat imageFormat = format switch
            {
                "jpeg" or "jpg" => ImageFormat.Jpeg,
                _ => ImageFormat.Png,
            };
            bitmap.Save(stream, imageFormat);
            var bytes = stream.ToArray();

            var result = new ScreenSnapResult
            {
                Format = imageFormat == ImageFormat.Jpeg ? "jpeg" : "png",
                Width = bitmap.Width,
                Height = bitmap.Height,
                Base64 = Convert.ToBase64String(bytes),
                SizeBytes = bytes.Length,
            };

            var payload = JsonSerializer.SerializeToNode(result, ProtocolJson.Options);
            return Task.FromResult(NodeInvokeResult.Success(payload));
        }
        catch (Exception ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("CAPTURE_FAILED", ex.Message));
        }
    }

    /// <summary>
    /// Compute the virtual-desktop rectangle spanning every attached monitor.
    /// Uses <see cref="NativeMethods.GetSystemMetrics"/> so we avoid a WinForms dep.
    /// </summary>
    private static Rectangle GetVirtualScreenBounds()
    {
        const int SM_XVIRTUALSCREEN = 76;
        const int SM_YVIRTUALSCREEN = 77;
        const int SM_CXVIRTUALSCREEN = 78;
        const int SM_CYVIRTUALSCREEN = 79;
        int x = NativeMethods.GetSystemMetrics(SM_XVIRTUALSCREEN);
        int y = NativeMethods.GetSystemMetrics(SM_YVIRTUALSCREEN);
        int w = NativeMethods.GetSystemMetrics(SM_CXVIRTUALSCREEN);
        int h = NativeMethods.GetSystemMetrics(SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0)
        {
            // Fallback: primary screen metrics
            const int SM_CXSCREEN = 0;
            const int SM_CYSCREEN = 1;
            w = NativeMethods.GetSystemMetrics(SM_CXSCREEN);
            h = NativeMethods.GetSystemMetrics(SM_CYSCREEN);
            x = 0;
            y = 0;
        }
        return new Rectangle(x, y, w, h);
    }

    private sealed class ScreenSnapParams
    {
        [System.Text.Json.Serialization.JsonPropertyName("format")]
        public string? Format { get; init; }
    }

    private sealed class ScreenSnapResult
    {
        [System.Text.Json.Serialization.JsonPropertyName("format")]
        public required string Format { get; init; }

        [System.Text.Json.Serialization.JsonPropertyName("width")]
        public required int Width { get; init; }

        [System.Text.Json.Serialization.JsonPropertyName("height")]
        public required int Height { get; init; }

        [System.Text.Json.Serialization.JsonPropertyName("base64")]
        public required string Base64 { get; init; }

        [System.Text.Json.Serialization.JsonPropertyName("sizeBytes")]
        public required int SizeBytes { get; init; }
    }
}
