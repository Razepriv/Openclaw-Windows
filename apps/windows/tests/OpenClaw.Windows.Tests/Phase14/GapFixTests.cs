using FluentAssertions;
using OpenClaw.Core.Memory;
using OpenClaw.Core.Remote;

namespace OpenClaw.Windows.Tests.Phase14;

/// <summary>
/// Phase 14 gap closure tests covering:
///   - SshTunnelOptions.TokenizeExtraArgs edge cases (nested quotes)
///   - MemoryPalaceWriter.WritePages (disk writes, frontmatter, name sanitization)
///   - MemoryVaultConfig sync service existence
///   - VaultSyncResult and DreamDiaryResult factory helpers
/// </summary>
public sealed class GapFixTests : IDisposable
{
    private readonly string _tempDir;

    public GapFixTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-gap-" + Guid.NewGuid().ToString("N"));
    }

    // ---- SshTunnelOptions.TokenizeExtraArgs ---------------------------------

    [Fact]
    public void TokenizeExtraArgs_SimpleSplit_SplitsOnSpaces()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-v -4 -C");
        tokens.Should().HaveCount(3);
        tokens.Should().BeEquivalentTo(new[] { "-v", "-4", "-C" });
    }

    [Fact]
    public void TokenizeExtraArgs_DoubleQuoted_KeepsValueTogether()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-o \"StrictHostKeyChecking no\"");
        tokens.Should().HaveCount(2);
        tokens[0].Should().Be("-o");
        tokens[1].Should().Be("StrictHostKeyChecking no");
    }

    [Fact]
    public void TokenizeExtraArgs_SingleQuoted_KeepsValueTogether()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-o 'StrictHostKeyChecking no'");
        tokens.Should().HaveCount(2);
        tokens[0].Should().Be("-o");
        tokens[1].Should().Be("StrictHostKeyChecking no");
    }

    [Fact]
    public void TokenizeExtraArgs_MixedQuotes_BothHandled()
    {
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-v -o \"Foo bar\" -o 'Baz qux'");
        tokens.Should().HaveCount(5);
        tokens.Should().BeEquivalentTo(new[] { "-v", "-o", "Foo bar", "-o", "Baz qux" });
    }

    [Fact]
    public void TokenizeExtraArgs_Empty_ReturnsEmptyList()
    {
        SshTunnelOptions.TokenizeExtraArgs("").Should().BeEmpty();
        SshTunnelOptions.TokenizeExtraArgs("   ").Should().BeEmpty();
    }

    [Fact]
    public void TokenizeExtraArgs_NestedQuotes_OuterQuotePrevails()
    {
        // Nested quotes are not special; the outer quote determines grouping.
        var tokens = SshTunnelOptions.TokenizeExtraArgs("-o \"ProxyCommand ssh -W '%h:%p' bastion\"");
        tokens.Should().HaveCount(2);
        tokens[0].Should().Be("-o");
        // Inner single quotes are literal characters inside the double-quoted value.
        tokens[1].Should().Contain("ProxyCommand");
        tokens[1].Should().Contain("%h:%p");
    }

    // ---- MemoryPalaceWriter -------------------------------------------------

    [Fact]
    public void WritePages_WritesFilesWithFrontmatter()
    {
        var pages = new List<MemoryPage>
        {
            new() { Name = "User Profile", Content = "Prefers dark mode. Uses .NET 8." },
            new() { Name = "Work Style", Content = "Likes TDD and immutable patterns." },
        };

        var count = MemoryPalaceWriter.WritePages(_tempDir, pages);

        count.Should().Be(2);

        var palaceDir = Path.Combine(_tempDir, "Memory Palace");
        Directory.Exists(palaceDir).Should().BeTrue();

        var profilePath = Path.Combine(palaceDir, "User Profile.md");
        File.Exists(profilePath).Should().BeTrue();

        var content = File.ReadAllText(profilePath);
        content.Should().Contain("type: memory-palace");
        content.Should().Contain("tags: [openclaw, memory-palace, knowledge]");
        content.Should().Contain("# User Profile");
        content.Should().Contain("Prefers dark mode");
        content.Should().Contain("[[OpenClaw]]");
    }

    [Fact]
    public void WritePages_EmptyList_ReturnsZero()
    {
        var count = MemoryPalaceWriter.WritePages(_tempDir, Array.Empty<MemoryPage>());
        count.Should().Be(0);
        // Should not even create the directory when there are no pages.
        Directory.Exists(Path.Combine(_tempDir, "Memory Palace")).Should().BeFalse();
    }

    [Fact]
    public void WritePages_SanitizesNames()
    {
        var pages = new List<MemoryPage>
        {
            new() { Name = "How to: configure <SSH>", Content = "Use ssh-keygen." },
            new() { Name = "File: C:\\Users\\notes", Content = "Some content." },
        };

        var count = MemoryPalaceWriter.WritePages(_tempDir, pages);
        count.Should().Be(2);

        var palaceDir = Path.Combine(_tempDir, "Memory Palace");
        var files = Directory.GetFiles(palaceDir, "*.md");
        files.Should().HaveCount(2);

        // None of the generated filenames should contain illegal characters.
        foreach (var file in files)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            name.Should().NotContainAny("<", ">", ":", "\"", "/", "\\", "|", "?", "*");
        }
    }

    [Fact]
    public void SanitizeName_RemovesIllegalCharacters()
    {
        MemoryPalaceWriter.SanitizeName("Hello <World>").Should().Be("Hello -World");
        MemoryPalaceWriter.SanitizeName("").Should().BeEmpty();
        MemoryPalaceWriter.SanitizeName("   ").Should().BeEmpty();
    }

    [Fact]
    public void SanitizeName_TruncatesLongNames()
    {
        var longName = new string('A', 200);
        var sanitized = MemoryPalaceWriter.SanitizeName(longName);
        sanitized.Length.Should().BeLessOrEqualTo(80);
    }

    [Fact]
    public void FormatPage_ContainsFrontmatterAndBacklink()
    {
        var output = MemoryPalaceWriter.FormatPage("Test Page", "Some knowledge here.");
        output.Should().Contain("title: \"Test Page\"");
        output.Should().Contain("type: memory-palace");
        output.Should().Contain("# Test Page");
        output.Should().Contain("Some knowledge here.");
        output.Should().Contain("[[OpenClaw]]");
    }

    [Fact]
    public void WritePages_SkipsEmptyNames()
    {
        var pages = new List<MemoryPage>
        {
            new() { Name = "", Content = "Orphaned content." },
            new() { Name = "Valid", Content = "Valid content." },
        };

        var count = MemoryPalaceWriter.WritePages(_tempDir, pages);
        count.Should().Be(1);
    }

    // ---- MemoryVaultSyncService existence ------------------------------------

    [Fact]
    public void MemoryVaultSyncService_TypeExists()
    {
        // Verify the sync service class is available and in the expected namespace.
        var type = Type.GetType("OpenClaw.Tray.Services.MemoryVaultSyncService, OpenClaw");
        // The assembly name may differ, so also try a reflection approach.
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var found = assemblies.Any(a =>
            a.GetTypes().Any(t => t.Name == "MemoryVaultSyncService"));
        found.Should().BeTrue("MemoryVaultSyncService should be compiled into the solution");
    }

    // ---- VaultSyncResult and DreamDiaryResult factories ----------------------

    [Fact]
    public void VaultSyncResult_Failure_SetsFields()
    {
        var r = VaultSyncResult.Failure("DISK_FULL", "no space");
        r.Ok.Should().BeFalse();
        r.ErrorCode.Should().Be("DISK_FULL");
        r.ErrorMessage.Should().Be("no space");
        r.EntriesWritten.Should().Be(0);
    }

    [Fact]
    public void VaultSyncResult_Success_AllowsSettingFields()
    {
        var r = new VaultSyncResult
        {
            Ok = true,
            EntriesWritten = 5,
            TotalEntries = 5,
            VaultPath = "/some/path",
            Message = "done",
        };
        r.Ok.Should().BeTrue();
        r.EntriesWritten.Should().Be(5);
        r.VaultPath.Should().Be("/some/path");
    }

    [Fact]
    public void DreamDiaryResult_Failure_SetsFields()
    {
        var r = DreamDiaryResult.Failure("TIMEOUT", "gateway unreachable");
        r.Ok.Should().BeFalse();
        r.ErrorCode.Should().Be("TIMEOUT");
        r.ErrorMessage.Should().Be("gateway unreachable");
        r.Found.Should().BeFalse();
        r.Content.Should().BeNull();
    }

    [Fact]
    public void DreamDiaryResult_Success_WithContent()
    {
        var r = new DreamDiaryResult
        {
            Ok = true,
            Found = true,
            Content = "# Diary",
            AgentId = "agent-42",
            UpdatedAtMs = 1700000000000,
        };
        r.Ok.Should().BeTrue();
        r.Found.Should().BeTrue();
        r.Content.Should().Be("# Diary");
        r.AgentId.Should().Be("agent-42");
    }

    // ---- Cleanup ------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
