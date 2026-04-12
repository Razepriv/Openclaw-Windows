using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenClaw.Core.Remote;

/// <summary>
/// Concrete <see cref="ITailscaleClient"/> that shells out to
/// <c>tailscale.exe status --json</c> and parses the result. Supports
/// being injected with a custom executable path or a custom subprocess
/// runner so unit tests can feed it canned stdout/stderr without actually
/// launching Tailscale.
/// </summary>
public sealed class TailscaleClient : ITailscaleClient
{
    /// <summary>
    /// Default file paths to probe for the Tailscale CLI on Windows,
    /// in precedence order. The first hit wins.
    /// </summary>
    public static IReadOnlyList<string> DefaultProbePaths { get; } = new[]
    {
        // ProgramFiles install (most common)
        @"C:\Program Files\Tailscale\tailscale.exe",
        // ProgramFiles (x86) — older versions
        @"C:\Program Files (x86)\Tailscale\tailscale.exe",
        // Scoop shim
        @"%USERPROFILE%\scoop\shims\tailscale.exe",
    };

    /// <summary>Signature for a subprocess runner that captures stdout/stderr/exit.</summary>
    public delegate Task<ProcessRunResult> ProcessRunner(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken);

    private readonly ProcessRunner _runner;
    private readonly Func<string?> _executableResolver;

    /// <summary>
    /// Construct a client using the default executable probe + a real
    /// <c>System.Diagnostics.Process</c> runner.
    /// </summary>
    public TailscaleClient()
        : this(DefaultExecutableResolver, DefaultRunner)
    {
    }

    /// <summary>
    /// Construct a client with an injected runner — used by tests to
    /// return canned stdout/stderr instead of actually launching a
    /// subprocess.
    /// </summary>
    public TailscaleClient(Func<string?> executableResolver, ProcessRunner runner)
    {
        _executableResolver = executableResolver ?? throw new ArgumentNullException(nameof(executableResolver));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public string? ResolveExecutable() => _executableResolver();

    public async Task<TailscaleStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var executable = _executableResolver();
        if (string.IsNullOrEmpty(executable))
        {
            return TailscaleStatusSnapshot.NotInstalled();
        }

        ProcessRunResult run;
        try
        {
            run = await _runner(executable, new[] { "status", "--json" }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return TailscaleStatusSnapshot.Failure("RUNNER_ERROR", ex.Message);
        }

        if (run.ExitCode != 0)
        {
            var message = !string.IsNullOrWhiteSpace(run.Stderr) ? run.Stderr : $"tailscale status exited with code {run.ExitCode}";
            return TailscaleStatusSnapshot.Failure("EXIT_CODE", message.Trim());
        }

        return ParseStatusJson(run.Stdout);
    }

    /// <summary>
    /// Parse a raw <c>tailscale status --json</c> stdout blob into a
    /// <see cref="TailscaleStatusSnapshot"/>. Public so unit tests can
    /// feed it fixture JSON captured from a real Tailscale daemon.
    /// </summary>
    public static TailscaleStatusSnapshot ParseStatusJson(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return TailscaleStatusSnapshot.Failure("EMPTY", "tailscale status --json produced no output");
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(stdout);
        }
        catch (JsonException ex)
        {
            return TailscaleStatusSnapshot.Failure("BAD_JSON", ex.Message);
        }
        if (node is not JsonObject root)
        {
            return TailscaleStatusSnapshot.Failure("BAD_JSON", "tailscale status --json root is not an object");
        }

        var backend = root["BackendState"]?.GetValue<string>();
        var self = ParseSelf(root["Self"] as JsonObject);
        var peers = ParsePeers(root["Peer"] as JsonObject);

        return new TailscaleStatusSnapshot
        {
            Ok = true,
            Installed = true,
            Backend = backend,
            Self = self,
            Peers = peers,
            RawPayload = root.DeepClone(),
        };
    }

    private static TailscaleSelf? ParseSelf(JsonObject? obj)
    {
        if (obj is null) return null;
        try
        {
            return new TailscaleSelf
            {
                HostName = obj["HostName"]?.GetValue<string>(),
                DnsName = obj["DNSName"]?.GetValue<string>(),
                Id = obj["ID"]?.GetValue<string>(),
                TailscaleIps = ReadStringArray(obj["TailscaleIPs"] as JsonArray),
                Online = obj["Online"]?.GetValue<bool>(),
            };
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<TailscalePeer> ParsePeers(JsonObject? obj)
    {
        if (obj is null) return Array.Empty<TailscalePeer>();
        var list = new List<TailscalePeer>(obj.Count);
        foreach (var kvp in obj)
        {
            if (kvp.Value is not JsonObject peer) continue;
            try
            {
                var id = peer["ID"]?.GetValue<string>() ?? kvp.Key;
                if (string.IsNullOrEmpty(id)) continue;
                list.Add(new TailscalePeer
                {
                    Id = id,
                    HostName = peer["HostName"]?.GetValue<string>(),
                    DnsName = peer["DNSName"]?.GetValue<string>(),
                    OS = peer["OS"]?.GetValue<string>(),
                    TailscaleIps = ReadStringArray(peer["TailscaleIPs"] as JsonArray),
                    Online = peer["Online"]?.GetValue<bool>() ?? false,
                    Tags = ReadStringArray(peer["Tags"] as JsonArray),
                });
            }
            catch
            {
                // Skip malformed peers — don't kill the whole list.
            }
        }
        return list;
    }

    private static IReadOnlyList<string> ReadStringArray(JsonArray? array)
    {
        if (array is null) return Array.Empty<string>();
        var result = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var s))
            {
                result.Add(s);
            }
        }
        return result;
    }

    private static string? DefaultExecutableResolver()
    {
        // PATH lookup first — covers chocolatey and manual installs.
        var pathValue = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathValue))
        {
            foreach (var dir in pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim(), "tailscale.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch
                {
                    // Malformed PATH entries: skip.
                }
            }
        }
        // Fall back to the canonical install directories.
        foreach (var raw in DefaultProbePaths)
        {
            try
            {
                var expanded = Environment.ExpandEnvironmentVariables(raw);
                if (File.Exists(expanded)) return expanded;
            }
            catch
            {
                // Probe failures are non-fatal.
            }
        }
        return null;
    }

    private static async Task<ProcessRunResult> DefaultRunner(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        using var process = new Process();
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }
        process.StartInfo = startInfo;

        if (!process.Start())
        {
            return new ProcessRunResult { ExitCode = -1, Stdout = string.Empty, Stderr = "Process.Start returned false" };
        }
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        return new ProcessRunResult { ExitCode = process.ExitCode, Stdout = stdout, Stderr = stderr };
    }
}

/// <summary>Result of a captured subprocess invocation.</summary>
public sealed class ProcessRunResult
{
    public required int ExitCode { get; init; }
    public required string Stdout { get; init; }
    public required string Stderr { get; init; }
}
