using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>system.open_url</c> — open a URL in the user's default browser.
/// Uses <see cref="Process.Start(ProcessStartInfo)"/> with
/// <c>UseShellExecute=true</c> so the registered default-protocol handler
/// is invoked, matching the macOS <c>SystemRunSettingsView</c> "open URL"
/// surface.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemOpenUrlHandler : INodeCommandHandler
{
    private readonly ILogger<SystemOpenUrlHandler> _logger;

    public SystemOpenUrlHandler(ILogger<SystemOpenUrlHandler>? logger = null)
    {
        _logger = logger ?? NullLogger<SystemOpenUrlHandler>.Instance;
    }

    public string Command => "system.open_url";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "system.open_url",
        Description = "Open a URL in the user's default browser.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        OpenUrlParams? p;
        try
        {
            p = parameters?.Deserialize<OpenUrlParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid system.open_url params: {ex.Message}"));
        }

        if (p is null || string.IsNullOrWhiteSpace(p.Url))
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", "system.open_url requires a url"));
        }

        // Reject non-http(s) schemes up front to avoid opening arbitrary
        // protocol handlers (mailto:, file:, custom: ...). Phase 6 only
        // wires web URLs so agents can hand off tabs to the default browser.
        if (!Uri.TryCreate(p.Url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_URL", "system.open_url only accepts http:// and https:// URLs"));
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true,
            });
            var payload = JsonSerializer.SerializeToNode(new { opened = true, url = uri.AbsoluteUri }, ProtocolJson.Options);
            return Task.FromResult(NodeInvokeResult.Success(payload));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to open URL {Url}", p.Url);
            return Task.FromResult(NodeInvokeResult.Failure("OPEN_FAILED", ex.Message));
        }
    }

    internal sealed class OpenUrlParams
    {
        [JsonPropertyName("url")]
        public string? Url { get; init; }
    }
}

/// <summary>
/// <c>system.open_file</c> — open a file with its associated application
/// using shell <c>open</c> verb. Rejects paths that don't exist to give
/// the agent a clean error code instead of a silent failure.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemOpenFileHandler : INodeCommandHandler
{
    private readonly ILogger<SystemOpenFileHandler> _logger;

    public SystemOpenFileHandler(ILogger<SystemOpenFileHandler>? logger = null)
    {
        _logger = logger ?? NullLogger<SystemOpenFileHandler>.Instance;
    }

    public string Command => "system.open_file";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "system.open_file",
        Description = "Open a file with its associated application.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        OpenFileParams? p;
        try
        {
            p = parameters?.Deserialize<OpenFileParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid system.open_file params: {ex.Message}"));
        }

        if (p is null || string.IsNullOrWhiteSpace(p.Path))
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", "system.open_file requires a path"));
        }

        var fullPath = Path.GetFullPath(p.Path);
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
        {
            return Task.FromResult(NodeInvokeResult.Failure("NOT_FOUND", $"Path not found: {fullPath}"));
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = fullPath,
                UseShellExecute = true,
            });
            var payload = JsonSerializer.SerializeToNode(new { opened = true, path = fullPath }, ProtocolJson.Options);
            return Task.FromResult(NodeInvokeResult.Success(payload));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to open file {Path}", fullPath);
            return Task.FromResult(NodeInvokeResult.Failure("OPEN_FAILED", ex.Message));
        }
    }

    internal sealed class OpenFileParams
    {
        [JsonPropertyName("path")]
        public string? Path { get; init; }
    }
}

/// <summary>
/// <c>system.reveal</c> — reveal a file in File Explorer (select the file
/// in its parent folder). Equivalent to the macOS Finder "Reveal in Finder"
/// affordance.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemRevealHandler : INodeCommandHandler
{
    private readonly ILogger<SystemRevealHandler> _logger;

    public SystemRevealHandler(ILogger<SystemRevealHandler>? logger = null)
    {
        _logger = logger ?? NullLogger<SystemRevealHandler>.Instance;
    }

    public string Command => "system.reveal";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "system.reveal",
        Description = "Reveal a file in File Explorer (select it in its parent folder).",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        SystemOpenFileHandler.OpenFileParams? p;
        try
        {
            p = parameters?.Deserialize<SystemOpenFileHandler.OpenFileParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid system.reveal params: {ex.Message}"));
        }

        if (p is null || string.IsNullOrWhiteSpace(p.Path))
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", "system.reveal requires a path"));
        }

        var fullPath = Path.GetFullPath(p.Path);
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
        {
            return Task.FromResult(NodeInvokeResult.Failure("NOT_FOUND", $"Path not found: {fullPath}"));
        }

        try
        {
            // explorer /select,"C:\path\to\file.txt" opens the parent folder
            // and highlights the target. Quotes matter for paths with spaces.
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{fullPath}\"",
                UseShellExecute = false,
            });
            var payload = JsonSerializer.SerializeToNode(new { revealed = true, path = fullPath }, ProtocolJson.Options);
            return Task.FromResult(NodeInvokeResult.Success(payload));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to reveal {Path}", fullPath);
            return Task.FromResult(NodeInvokeResult.Failure("REVEAL_FAILED", ex.Message));
        }
    }
}

/// <summary>
/// <c>system.lock</c> — lock the workstation via <c>LockWorkStation</c>.
/// Matches macOS <c>CGSession -suspend</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemLockHandler : INodeCommandHandler
{
    public string Command => "system.lock";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "system.lock",
        Description = "Lock the Windows workstation.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var ok = NativeMethods.LockWorkStation();
            if (!ok)
            {
                var code = Marshal.GetLastWin32Error();
                return Task.FromResult(NodeInvokeResult.Failure("LOCK_FAILED", $"LockWorkStation returned false (last error {code})"));
            }
            var payload = JsonSerializer.SerializeToNode(new { locked = true }, ProtocolJson.Options);
            return Task.FromResult(NodeInvokeResult.Success(payload));
        }
        catch (Exception ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("LOCK_FAILED", ex.Message));
        }
    }
}

/// <summary>
/// <c>system.sleep</c> — suspend the system (sleep, not hibernate) via
/// <c>SetSuspendState</c>. Matches macOS <c>pmset sleepnow</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemSleepHandler : INodeCommandHandler
{
    public string Command => "system.sleep";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "system.sleep",
        Description = "Put the Windows system into sleep mode.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var ok = NativeMethods.SetSuspendState(bHibernate: false, bForce: false, bWakeupEventsDisabled: false);
            if (!ok)
            {
                var code = Marshal.GetLastWin32Error();
                return Task.FromResult(NodeInvokeResult.Failure("SLEEP_FAILED", $"SetSuspendState returned false (last error {code})"));
            }
            var payload = JsonSerializer.SerializeToNode(new { suspended = true }, ProtocolJson.Options);
            return Task.FromResult(NodeInvokeResult.Success(payload));
        }
        catch (Exception ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("SLEEP_FAILED", ex.Message));
        }
    }
}
