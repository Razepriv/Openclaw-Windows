namespace OpenClaw.Core.Memory;

/// <summary>
/// Transport-agnostic contract for fetching the dream diary from the
/// gateway. The concrete <see cref="MemoryVaultClient"/> wraps
/// <c>doctor.memory.dreamDiary</c>; unit tests inject a fake that
/// returns canned markdown.
/// </summary>
public interface IMemoryVaultClient
{
    Task<DreamDiaryResult> GetDreamDiaryAsync(CancellationToken cancellationToken = default);
}
