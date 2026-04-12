namespace OpenClaw.Core.Update;

/// <summary>
/// Phase 12 in-place update apply contract. The concrete
/// <c>LauncherBootstrapApplier</c> writes a short PowerShell helper
/// that waits for the current process to exit, copies the staged
/// artifact over the running install, and relaunches. Tests inject a
/// fake that records the apply call without touching the filesystem.
/// </summary>
public interface IUpdateApplier
{
    /// <summary>
    /// Apply the staged update at <paramref name="stagedFilePath"/>.
    /// Returns a snapshot describing whether the apply was scheduled —
    /// the tray is expected to call <c>Application.Current.Shutdown()</c>
    /// shortly after a successful scheduling so the helper can swap
    /// files while the exe is down.
    /// </summary>
    UpdateApplyResult ScheduleApply(string stagedFilePath);
}

/// <summary>Outcome of <see cref="IUpdateApplier.ScheduleApply"/>.</summary>
public sealed class UpdateApplyResult
{
    public required bool Ok { get; init; }
    public string? HelperScriptPath { get; init; }
    public int? HelperProcessId { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static UpdateApplyResult Success(string helperScriptPath, int? helperPid) => new()
    {
        Ok = true,
        HelperScriptPath = helperScriptPath,
        HelperProcessId = helperPid,
    };

    public static UpdateApplyResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}
