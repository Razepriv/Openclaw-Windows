using System.Text.Json.Serialization;

namespace OpenClaw.Core.Remote;

/// <summary>
/// Phase 7: persisted options for an SSH tunnel used to reach a remote
/// gateway. The tray starts <c>ssh -L local:gateway-host:gateway-port
/// user@ssh-host -N</c> as a background process on activate, then the
/// connection service dials <c>ws://127.0.0.1:{LocalPort}/</c>.
/// </summary>
public sealed class SshTunnelOptions
{
    /// <summary>
    /// SSH user@host target. For example, <c>ubuntu@vps.example.com</c>.
    /// Required.
    /// </summary>
    [JsonPropertyName("sshHost")]
    public required string SshHost { get; set; }

    /// <summary>SSH port on the remote host. Default <c>22</c>.</summary>
    [JsonPropertyName("sshPort")]
    public int SshPort { get; set; } = 22;

    /// <summary>
    /// Local loopback port to bind. The Windows tray dials this port for
    /// the gateway connection. Default <c>18789</c>.
    /// </summary>
    [JsonPropertyName("localPort")]
    public int LocalPort { get; set; } = 18789;

    /// <summary>
    /// Gateway host as seen from the SSH remote. Usually <c>127.0.0.1</c>
    /// — the tunnel points at the loopback of the remote host so the
    /// gateway does not need a public listener.
    /// </summary>
    [JsonPropertyName("remoteHost")]
    public string RemoteHost { get; set; } = "127.0.0.1";

    /// <summary>Gateway port on the remote side. Default <c>18789</c>.</summary>
    [JsonPropertyName("remotePort")]
    public int RemotePort { get; set; } = 18789;

    /// <summary>
    /// Absolute path to an identity/private key file (<c>-i</c>). Null →
    /// the SSH client's default agent/config applies.
    /// </summary>
    [JsonPropertyName("identityFile")]
    public string? IdentityFile { get; set; }

    /// <summary>Additional free-form SSH flags passed before the target.</summary>
    [JsonPropertyName("extraArgs")]
    public string? ExtraArgs { get; set; }

    /// <summary>
    /// Build the <c>ssh.exe</c> argument list corresponding to these
    /// options. Includes <c>-N</c> (no remote command) and
    /// <c>-o ExitOnForwardFailure=yes</c> so a failed forward kills the
    /// process cleanly instead of sitting idle.
    /// </summary>
    public IReadOnlyList<string> BuildArguments()
    {
        var args = new List<string>
        {
            "-N",
            "-o", "ExitOnForwardFailure=yes",
            "-o", "ServerAliveInterval=30",
            "-o", "ServerAliveCountMax=3",
            "-L", $"{LocalPort}:{RemoteHost}:{RemotePort}",
            "-p", SshPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (!string.IsNullOrEmpty(IdentityFile))
        {
            args.Add("-i");
            args.Add(IdentityFile);
        }
        if (!string.IsNullOrEmpty(ExtraArgs))
        {
            foreach (var token in TokenizeExtraArgs(ExtraArgs))
            {
                args.Add(token);
            }
        }
        args.Add(SshHost);
        return args;
    }

    /// <summary>
    /// Quote-aware tokenizer for <see cref="ExtraArgs"/>. Respects both
    /// double-quoted and single-quoted strings so values like
    /// <c>-o "StrictHostKeyChecking no"</c> produce two tokens
    /// (<c>-o</c> and <c>StrictHostKeyChecking no</c>) instead of three.
    /// Public so unit tests can exercise the parsing independently.
    /// </summary>
    public static IReadOnlyList<string> TokenizeExtraArgs(string input)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        char? inQuote = null;

        foreach (var ch in input)
        {
            if (inQuote.HasValue)
            {
                if (ch == inQuote.Value)
                {
                    inQuote = null; // close the quote — don't add the quote char itself
                }
                else
                {
                    current.Append(ch);
                }
            }
            else if (ch == '"' || ch == '\'')
            {
                inQuote = ch;
            }
            else if (ch == ' ' || ch == '\t')
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(ch);
            }
        }
        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }
        return tokens;
    }

    public SshTunnelOptions Clone() => new()
    {
        SshHost = SshHost,
        SshPort = SshPort,
        LocalPort = LocalPort,
        RemoteHost = RemoteHost,
        RemotePort = RemotePort,
        IdentityFile = IdentityFile,
        ExtraArgs = ExtraArgs,
    };
}
