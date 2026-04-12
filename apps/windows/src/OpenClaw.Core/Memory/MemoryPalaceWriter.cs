using System.Text;
using System.Text.RegularExpressions;

namespace OpenClaw.Core.Memory;

/// <summary>
/// A single page from the Memory Palace to be written into the Obsidian vault.
/// The caller (e.g. <see cref="MemoryVaultSyncService"/>) is responsible for
/// fetching pages from the gateway; this type is a pure data carrier.
/// </summary>
public sealed class MemoryPage
{
    public required string Name { get; init; }
    public required string Content { get; init; }
}

/// <summary>
/// Phase 14: writes Memory Palace pages as Obsidian-compatible markdown files
/// into the vault's <c>Memory Palace/</c> subdirectory. Each page gets YAML
/// frontmatter and an <c>[[OpenClaw]]</c> backlink so it integrates with
/// Obsidian's graph view and search.
///
/// This is a pure writer with no gateway interaction. The data comes from the
/// caller, which may obtain it from <c>doctor.memory.status</c>, a file-based
/// scan, or any other source.
/// </summary>
public static class MemoryPalaceWriter
{
    /// <summary>
    /// Write pages to <c>{vaultPath}/Memory Palace/{name}.md</c> with YAML
    /// frontmatter, the page content, and an <c>[[OpenClaw]]</c> backlink.
    /// Returns the count of pages successfully written. Pages with invalid
    /// or empty names are skipped. Existing files are overwritten.
    /// </summary>
    public static int WritePages(string vaultPath, IReadOnlyList<MemoryPage> pages)
    {
        ArgumentNullException.ThrowIfNull(vaultPath);
        ArgumentNullException.ThrowIfNull(pages);

        if (pages.Count == 0) return 0;

        var palaceDir = Path.Combine(vaultPath, "Memory Palace");
        Directory.CreateDirectory(palaceDir);

        var written = 0;
        foreach (var page in pages)
        {
            var safeName = SanitizeName(page.Name);
            if (string.IsNullOrWhiteSpace(safeName)) continue;

            try
            {
                var filePath = Path.Combine(palaceDir, safeName + ".md");
                var content = FormatPage(page.Name, page.Content);
                File.WriteAllText(filePath, content, Encoding.UTF8);
                written++;
            }
            catch
            {
                // Skip individual write failures; continue with the rest.
            }
        }

        return written;
    }

    /// <summary>
    /// Format a Memory Palace page as an Obsidian note with YAML frontmatter.
    /// Public so unit tests can verify the output without writing to disk.
    /// </summary>
    public static string FormatPage(string name, string content)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine($"title: \"{EscapeYaml(name)}\"");
        sb.AppendLine("type: memory-palace");
        sb.AppendLine("tags: [openclaw, memory-palace, knowledge]");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# {name}");
        sb.AppendLine();
        sb.AppendLine(content);
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine("*Synced by [[OpenClaw]] Windows companion.*");
        return sb.ToString();
    }

    /// <summary>
    /// Strip characters illegal in Windows file names and clamp length.
    /// Public for test access.
    /// </summary>
    public static string SanitizeName(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;

        // Strip characters that are illegal in Windows file names.
        var safe = Regex.Replace(input.Trim(), @"[<>:""/\\|?*\x00-\x1F]", "-");

        // Collapse multiple consecutive dashes.
        safe = Regex.Replace(safe, @"-{2,}", "-").Trim('-');

        return safe.Length > 80 ? safe.Substring(0, 80).TrimEnd('-') : safe;
    }

    private static string EscapeYaml(string value)
    {
        return value.Replace("\"", "\\\"");
    }
}
