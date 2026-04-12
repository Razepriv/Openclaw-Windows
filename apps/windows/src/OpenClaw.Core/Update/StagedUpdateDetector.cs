using System.Runtime.Versioning;

namespace OpenClaw.Core.Update;

/// <summary>
/// Phase 9: locates previously-downloaded update artifacts that the
/// user has not yet applied. The downloader stages files under
/// <c>%LOCALAPPDATA%\OpenClaw\updates\</c> in Phase 8; on the next
/// tray launch the detector enumerates that directory, keeps the
/// newest entry per version prefix, and exposes them so the tray can
/// prompt the user to run the installer.
/// </summary>
public sealed class StagedUpdateDetector
{
    private readonly string _stagingDirectory;

    public StagedUpdateDetector(string? stagingDirectory = null)
    {
        _stagingDirectory = stagingDirectory ?? DefaultStagingDirectory();
    }

    /// <summary>
    /// Return every staged artifact found in the staging directory.
    /// Never throws — missing directory returns an empty list.
    /// </summary>
    public IReadOnlyList<StagedUpdate> Enumerate()
    {
        try
        {
            if (!Directory.Exists(_stagingDirectory)) return Array.Empty<StagedUpdate>();
            var files = Directory.EnumerateFiles(_stagingDirectory, "*", SearchOption.TopDirectoryOnly);
            var result = new List<StagedUpdate>();
            foreach (var file in files)
            {
                FileInfo info;
                try { info = new FileInfo(file); } catch { continue; }
                if (info.Length <= 0) continue;
                result.Add(new StagedUpdate
                {
                    FilePath = info.FullName,
                    FileName = info.Name,
                    Length = info.Length,
                    StagedAt = info.LastWriteTimeUtc,
                });
            }
            // Newest first so the UI picks up the latest staged file
            // if multiple downloads accumulated.
            return result.OrderByDescending(e => e.StagedAt).ToList();
        }
        catch
        {
            return Array.Empty<StagedUpdate>();
        }
    }

    /// <summary>Delete every staged artifact. Used after successful apply or explicit cleanup.</summary>
    public int CleanAll()
    {
        var removed = 0;
        try
        {
            if (!Directory.Exists(_stagingDirectory)) return 0;
            foreach (var file in Directory.EnumerateFiles(_stagingDirectory))
            {
                try { File.Delete(file); removed++; }
                catch { /* best-effort */ }
            }
        }
        catch { /* swallow — non-critical */ }
        return removed;
    }

    /// <summary>Directory the detector is scanning — exposed for UI labeling.</summary>
    public string StagingDirectory => _stagingDirectory;

    internal static string DefaultStagingDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "OpenClaw", "updates");
    }
}

/// <summary>A single staged update artifact on disk.</summary>
public sealed class StagedUpdate
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public required long Length { get; init; }
    public required DateTime StagedAt { get; init; }
}
