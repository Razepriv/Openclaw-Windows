using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenClaw.Protocol;

/// <summary>
/// Canonical JSON serialization options for the OpenClaw gateway wire protocol.
/// Matches the TypeScript server's camelCase JSON encoding with nulls omitted.
/// </summary>
public static class ProtocolJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        NumberHandling = JsonNumberHandling.Strict,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = false,
    };

    public static JsonSerializerOptions IndentedOptions { get; } = new(Options)
    {
        WriteIndented = true,
    };
}
