namespace OpenClaw.Core.Update;

/// <summary>
/// Streams an update artifact from the appcast enclosure URL to a
/// staging file, verifying the optional SHA-256 hash and surfacing
/// progress to the UI. The downloaded file is left in place so the
/// (future) launcher bootstrap can apply it on next start.
/// </summary>
public interface IUpdateDownloader
{
    /// <summary>
    /// Download the artifact associated with <paramref name="item"/> into
    /// the staging directory. Returns a snapshot of the result with the
    /// absolute file path and verified hash, or a failure shape when
    /// transport / verification fails.
    /// </summary>
    Task<UpdateDownloadResult> DownloadAsync(
        AppcastItem item,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Streaming progress report emitted while an update is downloading.</summary>
public sealed class UpdateDownloadProgress
{
    public required long BytesDownloaded { get; init; }
    public long? TotalBytes { get; init; }
    public double? Percent => TotalBytes is null or 0 ? null : BytesDownloaded * 100.0 / TotalBytes.Value;
}

/// <summary>Result of <see cref="IUpdateDownloader.DownloadAsync"/>.</summary>
public sealed class UpdateDownloadResult
{
    public required bool Ok { get; init; }
    public string? FilePath { get; init; }
    public long? Length { get; init; }
    public string? Sha256 { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static UpdateDownloadResult Success(string filePath, long length, string sha256) => new()
    {
        Ok = true,
        FilePath = filePath,
        Length = length,
        Sha256 = sha256,
    };

    public static UpdateDownloadResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}
