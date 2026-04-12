using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>system.run</c> — run a local shell command, capture stdout/stderr and exit code.
/// Matches the macOS <c>SystemRunSettingsView</c>/<c>ShellExecutor</c> surface but
/// dispatches through <c>cmd.exe /c</c> on Windows. Never throws; all failures are
/// encoded in a <see cref="NodeInvokeResult.Failure"/> envelope.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemRunHandler : INodeCommandHandler
{
    public const int DefaultMaxOutputBytes = 1_048_576; // 1 MiB

    private readonly ILogger<SystemRunHandler> _logger;

    public SystemRunHandler(ILogger<SystemRunHandler>? logger = null)
    {
        _logger = logger ?? NullLogger<SystemRunHandler>.Instance;
    }

    public string Command => "system.run";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "system.run",
        Description = "Execute a shell command and capture stdout/stderr/exit code.",
        Interactive = false,
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        SystemRunParams? p;
        try
        {
            p = parameters?.Deserialize<SystemRunParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid system.run params: {ex.Message}");
        }

        if (p is null || string.IsNullOrWhiteSpace(p.Command))
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", "system.run requires a non-empty command");
        }

        using var process = new Process();
        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /c {p.Command}",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = p.Stdin is not null,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (!string.IsNullOrWhiteSpace(p.WorkingDirectory) && Directory.Exists(p.WorkingDirectory))
        {
            startInfo.WorkingDirectory = p.WorkingDirectory;
        }

        if (p.Env is not null)
        {
            foreach (var (key, value) in p.Env)
            {
                startInfo.EnvironmentVariables[key] = value;
            }
        }

        process.StartInfo = startInfo;

        var stdoutBuilder = new StringBuilder();
        var stderrBuilder = new StringBuilder();
        var maxBytes = p.MaxOutputBytes ?? DefaultMaxOutputBytes;
        var stdoutTruncated = false;
        var stderrTruncated = false;

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            if (stdoutBuilder.Length + e.Data.Length > maxBytes)
            {
                stdoutTruncated = true;
                return;
            }
            stdoutBuilder.AppendLine(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            if (stderrBuilder.Length + e.Data.Length > maxBytes)
            {
                stderrTruncated = true;
                return;
            }
            stderrBuilder.AppendLine(e.Data);
        };

        try
        {
            if (!process.Start())
            {
                return NodeInvokeResult.Failure("START_FAILED", "Process.Start returned false");
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (p.Stdin is not null)
            {
                await process.StandardInput.WriteAsync(p.Stdin.AsMemory(), cancellationToken).ConfigureAwait(false);
                process.StandardInput.Close();
            }

            var timeout = p.TimeoutMs.HasValue && p.TimeoutMs.Value > 0
                ? TimeSpan.FromMilliseconds(p.TimeoutMs.Value)
                : TimeSpan.FromMinutes(5);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            return NodeInvokeResult.Failure("TIMEOUT", "system.run exceeded timeout");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "system.run failed");
            TryKill(process);
            return NodeInvokeResult.Failure("EXEC_FAILED", ex.Message);
        }

        var result = new SystemRunResult
        {
            ExitCode = process.ExitCode,
            Stdout = stdoutBuilder.ToString(),
            Stderr = stderrBuilder.ToString(),
            StdoutTruncated = stdoutTruncated,
            StderrTruncated = stderrTruncated,
            DurationMs = (long)(process.ExitTime - process.StartTime).TotalMilliseconds,
        };

        var payload = JsonSerializer.SerializeToNode(result, ProtocolJson.Options);
        return NodeInvokeResult.Success(payload);
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch { /* best-effort */ }
    }
}

internal sealed class SystemRunParams
{
    [System.Text.Json.Serialization.JsonPropertyName("command")]
    public string? Command { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("workingDirectory")]
    public string? WorkingDirectory { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("stdin")]
    public string? Stdin { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("env")]
    public Dictionary<string, string>? Env { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("timeoutMs")]
    public int? TimeoutMs { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("maxOutputBytes")]
    public int? MaxOutputBytes { get; init; }
}

internal sealed class SystemRunResult
{
    [System.Text.Json.Serialization.JsonPropertyName("exitCode")]
    public required int ExitCode { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("stdout")]
    public required string Stdout { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("stderr")]
    public required string Stderr { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("stdoutTruncated")]
    public bool StdoutTruncated { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("stderrTruncated")]
    public bool StderrTruncated { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("durationMs")]
    public long DurationMs { get; init; }
}
