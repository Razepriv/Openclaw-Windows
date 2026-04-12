using FluentAssertions;
using OpenClaw.Core.Memory;

namespace OpenClaw.Windows.Tests.Phase13;

public sealed class MemoryVaultSyncerTests : IDisposable
{
    private readonly string _tempDir;

    public MemoryVaultSyncerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-vault-" + Guid.NewGuid().ToString("N"));
    }

    private const string SampleDiary = """
        <!-- openclaw:dreaming:diary:start -->
        # Dream Diary

        ---

        *April 11, 2026, 3:00 AM*

        The user spent today building Phase 6. They value production-ready code.

        New facts learned:
        - Prefers Opus 4.6 for complex tasks
        - .NET SDK at C:\Users\Asus\.dotnet\

        ---

        *April 12, 2026, 3:00 AM*

        Phase 7 shipped. Remote gateway profiles with Tailscale + SSH tunnels.

        ---

        <!-- openclaw:dreaming:diary:end -->
        """;

    [Fact]
    public void ParseDiaryEntries_SampleDiary_ParsesTwoEntries()
    {
        var entries = MemoryVaultSyncer.ParseDiaryEntries(SampleDiary);
        entries.Should().HaveCount(2);
        entries[0].Date.Should().Be("April 11, 2026, 3:00 AM");
        entries[0].Body.Should().Contain("Phase 6");
        entries[0].Body.Should().Contain("Opus 4.6");
        entries[1].Date.Should().Be("April 12, 2026, 3:00 AM");
        entries[1].Body.Should().Contain("Phase 7");
    }

    [Fact]
    public void ParseDiaryEntries_EmptyContent_ReturnsEmpty()
    {
        MemoryVaultSyncer.ParseDiaryEntries("").Should().BeEmpty();
        MemoryVaultSyncer.ParseDiaryEntries("   ").Should().BeEmpty();
    }

    [Fact]
    public void ParseDiaryEntries_NoMarkers_ParsesFromFullContent()
    {
        var raw = """
            ---

            *March 1, 2026*

            Some entry without markers.

            ---
            """;
        var entries = MemoryVaultSyncer.ParseDiaryEntries(raw);
        entries.Should().HaveCount(1);
        entries[0].Date.Should().Be("March 1, 2026");
    }

    [Fact]
    public void FormatDailyNote_ContainsFrontmatterAndBody()
    {
        var entry = new DiaryEntry { Date = "April 11, 2026, 3:00 AM", Body = "User built Phase 6." };
        var note = MemoryVaultSyncer.FormatDailyNote(entry);
        note.Should().Contain("---");
        note.Should().Contain("date: \"April 11, 2026, 3:00 AM\"");
        note.Should().Contain("type: dream-diary");
        note.Should().Contain("tags: [openclaw, dreaming, memory]");
        note.Should().Contain("# Dream Diary");
        note.Should().Contain("User built Phase 6.");
        note.Should().Contain("[[OpenClaw]]");
    }

    [Fact]
    public async Task SyncAsync_DiaryNotFound_ReturnsOkWithZeroEntries()
    {
        var client = new FakeMemoryVaultClient(new DreamDiaryResult
        {
            Ok = true,
            Found = false,
        });
        var syncer = new MemoryVaultSyncer(client, _tempDir);
        var result = await syncer.SyncAsync();
        result.Ok.Should().BeTrue();
        result.EntriesWritten.Should().Be(0);
    }

    [Fact]
    public async Task SyncAsync_RealDiary_CreatesDailyNotes()
    {
        var client = new FakeMemoryVaultClient(new DreamDiaryResult
        {
            Ok = true,
            Found = true,
            Content = SampleDiary,
            UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
        var syncer = new MemoryVaultSyncer(client, _tempDir);
        var result = await syncer.SyncAsync();
        result.Ok.Should().BeTrue();
        result.EntriesWritten.Should().Be(2);

        // Verify vault structure
        Directory.Exists(Path.Combine(_tempDir, "Daily")).Should().BeTrue();
        File.Exists(Path.Combine(_tempDir, "DREAMS.md")).Should().BeTrue();
        File.Exists(Path.Combine(_tempDir, "README.md")).Should().BeTrue();

        // Verify daily note files
        var dailyFiles = Directory.GetFiles(Path.Combine(_tempDir, "Daily"), "*.md");
        dailyFiles.Should().HaveCount(2);

        // Verify content of a daily note
        var firstNote = File.ReadAllText(dailyFiles.First(f => f.Contains("2026-04-11")));
        firstNote.Should().Contain("type: dream-diary");
        firstNote.Should().Contain("Phase 6");
    }

    [Fact]
    public async Task SyncAsync_FetchFails_ReturnsFailure()
    {
        var client = new FakeMemoryVaultClient(DreamDiaryResult.Failure("TRANSPORT", "offline"));
        var syncer = new MemoryVaultSyncer(client, _tempDir);
        var result = await syncer.SyncAsync();
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
    }

    [Fact]
    public void VaultPath_Exposed()
    {
        var client = new FakeMemoryVaultClient(new DreamDiaryResult { Ok = true });
        var syncer = new MemoryVaultSyncer(client, _tempDir);
        syncer.VaultPath.Should().Be(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    private sealed class FakeMemoryVaultClient : IMemoryVaultClient
    {
        private readonly DreamDiaryResult _result;
        public FakeMemoryVaultClient(DreamDiaryResult result) { _result = result; }
        public Task<DreamDiaryResult> GetDreamDiaryAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_result);
    }
}

public sealed class MemoryVaultConfigTests
{
    [Fact]
    public void Defaults_AreSensible()
    {
        var cfg = new MemoryVaultConfig();
        cfg.Enabled.Should().BeFalse();
        cfg.VaultPath.Should().NotBeNullOrEmpty();
        cfg.SyncIntervalMinutes.Should().Be(30);
    }

    [Fact]
    public void Normalize_ClampsInterval()
    {
        var cfg = new MemoryVaultConfig { SyncIntervalMinutes = 1 };
        cfg.Normalize();
        cfg.SyncIntervalMinutes.Should().Be(5);

        cfg.SyncIntervalMinutes = 9999;
        cfg.Normalize();
        cfg.SyncIntervalMinutes.Should().Be(1440);
    }

    [Fact]
    public void Normalize_RestoresDefaultPathWhenBlank()
    {
        var cfg = new MemoryVaultConfig { VaultPath = "" };
        cfg.Normalize();
        cfg.VaultPath.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var cfg = new MemoryVaultConfig { Enabled = true, VaultPath = "/v", SyncIntervalMinutes = 15 };
        var copy = cfg.Clone();
        copy.Should().NotBeSameAs(cfg);
        copy.Enabled.Should().BeTrue();
        copy.VaultPath.Should().Be("/v");
    }

    [Fact]
    public void DreamDiaryResult_Failure_Factory()
    {
        var r = DreamDiaryResult.Failure("X", "y");
        r.Ok.Should().BeFalse();
        r.ErrorCode.Should().Be("X");
    }

    [Fact]
    public void VaultSyncResult_Failure_Factory()
    {
        var r = VaultSyncResult.Failure("X", "y");
        r.Ok.Should().BeFalse();
        r.ErrorCode.Should().Be("X");
    }
}
