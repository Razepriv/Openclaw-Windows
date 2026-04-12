namespace OpenClaw.Core.Update;

/// <summary>
/// Transport-agnostic contract for fetching an appcast and comparing
/// the latest item to the currently-running version. The concrete
/// <see cref="UpdateChecker"/> uses <see cref="HttpClient"/> to fetch the
/// feed; unit tests inject a fake feed provider.
/// </summary>
public interface IUpdateChecker
{
    /// <summary>
    /// Fetch the appcast from <paramref name="feedUrl"/>, parse it, and
    /// compare the latest item in <paramref name="channel"/> to
    /// <paramref name="currentVersion"/>. Never throws; transport and
    /// parse failures become a <see cref="UpdateCheckStatus.Failed"/>
    /// result.
    /// </summary>
    Task<UpdateCheckResult> CheckAsync(
        string feedUrl,
        Version currentVersion,
        string channel = "stable",
        CancellationToken cancellationToken = default);
}
