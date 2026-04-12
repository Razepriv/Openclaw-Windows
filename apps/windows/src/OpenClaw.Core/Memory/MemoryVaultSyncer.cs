using System.Text;
using System.Text.RegularExpressions;

namespace OpenClaw.Core.Memory;

/// <summary>
/// Phase 13: pulls the dream diary from the gateway and writes
/// Obsidian-compatible markdown files into the configured vault path.
///
/// Vault structure:
/// <code>
///   VaultPath/
///   ├── Daily/
///   │   ├── 2026-04-11.md
///   │   └── 2026-04-12.md
///   ├── DREAMS.md           (full raw diary mirror)
///   └── README.md           (auto-generated index)
/// </code>
///
/// Each daily note has YAML frontmatter so Obsidian's Dataview plugin
/// can query them, plus tags for graph-view grouping.
/// </summary>
public sealed class MemoryVaultSyncer
{
    private readonly IMemoryVaultClient _client;
    private readonly string _vaultPath;

    public MemoryVaultSyncer(IMemoryVaultClient client, string vaultPath)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _vaultPath = vaultPath ?? throw new ArgumentNullException(nameof(vaultPath));
    }

    /// <summary>
    /// Pull the dream diary and write to the vault. Returns a summary of
    /// what was written. Never throws — failures are captured in the
    /// result.
    /// </summary>
    public async Task<VaultSyncResult> SyncAsync(CancellationToken cancellationToken = default)
    {
        DreamDiaryResult diary;
        try
        {
            diary = await _client.GetDreamDiaryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return VaultSyncResult.Failure("FETCH_FAILED", ex.Message);
        }

        if (!diary.Ok)
        {
            return VaultSyncResult.Failure(diary.ErrorCode ?? "FETCH_FAILED", diary.ErrorMessage ?? "fetch failed");
        }
        if (!diary.Found || string.IsNullOrWhiteSpace(diary.Content))
        {
            return new VaultSyncResult
            {
                Ok = true,
                EntriesWritten = 0,
                Message = "No dream diary found on the gateway yet. Dreaming may not have run.",
            };
        }

        try
        {
            EnsureVaultStructure();
        }
        catch (Exception ex)
        {
            return VaultSyncResult.Failure("VAULT_INIT_FAILED", ex.Message);
        }

        // Write the full raw diary as a single file for reference.
        try
        {
            var rawPath = Path.Combine(_vaultPath, "DREAMS.md");
            File.WriteAllText(rawPath, diary.Content, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            return VaultSyncResult.Failure("WRITE_FAILED", $"Could not write DREAMS.md: {ex.Message}");
        }

        // Parse into per-date entries and write daily notes.
        var entries = ParseDiaryEntries(diary.Content);
        var dailyDir = Path.Combine(_vaultPath, "Daily");
        var written = 0;
        foreach (var entry in entries)
        {
            try
            {
                var fileName = SanitizeFileName(entry.Date) + ".md";
                var filePath = Path.Combine(dailyDir, fileName);
                var content = FormatDailyNote(entry);
                File.WriteAllText(filePath, content, Encoding.UTF8);
                written++;
            }
            catch
            {
                // Skip individual write failures; continue with the rest.
            }
        }

        // Write/update the vault README.
        try
        {
            WriteReadme(entries.Count, diary.UpdatedAtMs);
        }
        catch { /* best-effort */ }

        return new VaultSyncResult
        {
            Ok = true,
            EntriesWritten = written,
            TotalEntries = entries.Count,
            VaultPath = _vaultPath,
            Message = $"Synced {written} diary entries to {_vaultPath}",
        };
    }

    /// <summary>Vault path exposed for the UI.</summary>
    public string VaultPath => _vaultPath;

    // ---- Parsing ----------------------------------------------------------

    /// <summary>
    /// Parse the raw DREAMS.md content into per-date entries. The gateway
    /// writes entries separated by <c>\n---\n</c> with an asterisk-wrapped
    /// date line like <c>*April 11, 2026, 3:00 AM*</c>.
    ///
    /// Public so unit tests can drive the parser independently.
    /// </summary>
    public static IReadOnlyList<DiaryEntry> ParseDiaryEntries(string raw)
    {
        // Strip diary-marker comments if present.
        var content = raw;
        var startMatch = Regex.Match(content, @"<!--\s*openclaw:dreaming:diary:start\s*-->");
        var endMatch = Regex.Match(content, @"<!--\s*openclaw:dreaming:diary:end\s*-->");
        if (startMatch.Success && endMatch.Success && endMatch.Index > startMatch.Index)
        {
            content = content.Substring(
                startMatch.Index + startMatch.Length,
                endMatch.Index - startMatch.Index - startMatch.Length);
        }

        var blocks = content.Split("\n---\n", StringSplitOptions.RemoveEmptyEntries);
        var entries = new List<DiaryEntry>();

        foreach (var block in blocks)
        {
            var trimmed = block.Trim();
            if (trimmed.Length == 0) continue;

            var lines = trimmed.Split('\n');
            string date = string.Empty;
            var bodyLines = new List<string>();

            foreach (var line in lines)
            {
                var t = line.Trim();
                // Date lines are wrapped in *asterisks*
                if (string.IsNullOrEmpty(date) && t.StartsWith('*') && t.EndsWith('*') && t.Length > 2)
                {
                    date = t.Substring(1, t.Length - 2).Trim();
                    continue;
                }
                // Skip heading lines and HTML comments.
                if (t.StartsWith('#') || t.StartsWith("<!--")) continue;
                if (t.Length > 0) bodyLines.Add(t);
            }

            if (bodyLines.Count > 0)
            {
                entries.Add(new DiaryEntry
                {
                    Date = string.IsNullOrEmpty(date) ? $"Entry {entries.Count + 1}" : date,
                    Body = string.Join("\n", bodyLines),
                });
            }
        }
        return entries;
    }

    /// <summary>Format a diary entry as an Obsidian daily note with YAML frontmatter.</summary>
    public static string FormatDailyNote(DiaryEntry entry)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine($"date: \"{entry.Date}\"");
        sb.AppendLine("type: dream-diary");
        sb.AppendLine("tags: [openclaw, dreaming, memory]");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# Dream Diary — {entry.Date}");
        sb.AppendLine();
        sb.AppendLine(entry.Body);
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine("*Synced by [[OpenClaw]] Windows companion.*");
        return sb.ToString();
    }

    private void EnsureVaultStructure()
    {
        Directory.CreateDirectory(_vaultPath);
        Directory.CreateDirectory(Path.Combine(_vaultPath, "Daily"));
    }

    private void WriteReadme(int entryCount, long? updatedAtMs)
    {
        var updated = updatedAtMs.HasValue
            ? DateTimeOffset.FromUnixTimeMilliseconds(updatedAtMs.Value).LocalDateTime.ToString("g")
            : "unknown";
        var readme = $"""
            # OpenClaw Memory Vault

            This vault is synced from your OpenClaw gateway's Dreaming system.

            - **Diary entries**: {entryCount}
            - **Last gateway update**: {updated}
            - **Vault path**: `{_vaultPath}`

            ## Structure

            - `Daily/` — one note per dreaming run, with YAML frontmatter for Dataview queries
            - `DREAMS.md` — full raw diary mirror from the gateway

            ## Tips

            - Use Obsidian's **Graph View** to see connections between diary entries
            - Install the **Dataview** plugin to query entries: `dataview TABLE date, tags FROM "Daily"`
            - Tag entries with `#openclaw` to filter in search

            ---
            *Auto-generated by OpenClaw Windows companion.*
            """;
        File.WriteAllText(Path.Combine(_vaultPath, "README.md"), readme, Encoding.UTF8);
    }

    private static string SanitizeFileName(string input)
    {
        // Try to parse a date from the entry date string and format as
        // YYYY-MM-DD. Fall back to a sanitized version of the raw string.
        if (DateTimeOffset.TryParse(input, out var dto))
        {
            return dto.ToString("yyyy-MM-dd");
        }
        // Strip characters that are illegal in Windows file names.
        var safe = Regex.Replace(input, @"[<>:""/\\|?*]", "-");
        return safe.Length > 80 ? safe.Substring(0, 80) : safe;
    }
}

/// <summary>A single parsed diary entry from the gateway's DREAMS.md.</summary>
public sealed class DiaryEntry
{
    public required string Date { get; init; }
    public required string Body { get; init; }
}

/// <summary>Result of <see cref="MemoryVaultSyncer.SyncAsync"/>.</summary>
public sealed class VaultSyncResult
{
    public required bool Ok { get; init; }
    public int EntriesWritten { get; init; }
    public int TotalEntries { get; init; }
    public string? VaultPath { get; init; }
    public string? Message { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static VaultSyncResult Failure(string code, string message) => new()
    {
        Ok = false,
        ErrorCode = code,
        ErrorMessage = message,
    };
}
