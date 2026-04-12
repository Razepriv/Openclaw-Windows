namespace OpenClaw.Core.Memory;

/// <summary>
/// Result of fetching the dream diary from the gateway via
/// <c>doctor.memory.dreamDiary</c>.
/// </summary>
public sealed class DreamDiaryResult
{
    public required bool Ok { get; init; }
    public string? AgentId { get; init; }
    public bool Found { get; init; }
    public string? Content { get; init; }
    public long? UpdatedAtMs { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static DreamDiaryResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}
