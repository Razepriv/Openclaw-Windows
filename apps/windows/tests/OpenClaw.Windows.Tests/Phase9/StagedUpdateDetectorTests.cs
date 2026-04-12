using FluentAssertions;
using OpenClaw.Core.Update;

namespace OpenClaw.Windows.Tests.Phase9;

public sealed class StagedUpdateDetectorTests : IDisposable
{
    private readonly string _tempDir;

    public StagedUpdateDetectorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-staged-" + Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public void Enumerate_NoDirectory_ReturnsEmpty()
    {
        var detector = new StagedUpdateDetector(_tempDir);
        detector.Enumerate().Should().BeEmpty();
    }

    [Fact]
    public void Enumerate_SkipsEmptyFiles()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllBytes(Path.Combine(_tempDir, "empty.bin"), Array.Empty<byte>());
        File.WriteAllBytes(Path.Combine(_tempDir, "real.bin"), new byte[] { 1, 2, 3 });
        var detector = new StagedUpdateDetector(_tempDir);
        var result = detector.Enumerate();
        result.Should().ContainSingle();
        result[0].FileName.Should().Be("real.bin");
        result[0].Length.Should().Be(3);
    }

    [Fact]
    public void Enumerate_NewestFirst()
    {
        Directory.CreateDirectory(_tempDir);
        var older = Path.Combine(_tempDir, "old.bin");
        var newer = Path.Combine(_tempDir, "new.bin");
        File.WriteAllBytes(older, new byte[] { 0 });
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-2));
        File.WriteAllBytes(newer, new byte[] { 0 });
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow);
        var detector = new StagedUpdateDetector(_tempDir);
        var result = detector.Enumerate();
        result.Should().HaveCount(2);
        result[0].FileName.Should().Be("new.bin");
        result[1].FileName.Should().Be("old.bin");
    }

    [Fact]
    public void CleanAll_RemovesEveryFile()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllBytes(Path.Combine(_tempDir, "a.bin"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(_tempDir, "b.bin"), new byte[] { 2 });
        var detector = new StagedUpdateDetector(_tempDir);
        detector.CleanAll().Should().Be(2);
        Directory.EnumerateFiles(_tempDir).Should().BeEmpty();
    }

    [Fact]
    public void CleanAll_NoDirectory_ReturnsZero()
    {
        var detector = new StagedUpdateDetector(_tempDir);
        detector.CleanAll().Should().Be(0);
    }

    [Fact]
    public void StagingDirectory_ExposedForUi()
    {
        var detector = new StagedUpdateDetector(_tempDir);
        detector.StagingDirectory.Should().Be(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
