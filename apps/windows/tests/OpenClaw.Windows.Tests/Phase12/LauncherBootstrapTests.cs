using FluentAssertions;
using OpenClaw.Core.Update;

namespace OpenClaw.Windows.Tests.Phase12;

public sealed class LauncherBootstrapTests
{
    [Fact]
    public void BuildScript_ContainsKeyFragments()
    {
        var script = LauncherBootstrapApplier.BuildScript(
            stagedFilePath: @"C:\Users\me\AppData\Local\OpenClaw\updates\OpenClaw.exe",
            targetExePath: @"C:\Users\me\AppData\Local\Programs\OpenClaw\OpenClaw.exe",
            currentProcessId: 12345);

        script.Should().Contain("$targetPid = 12345");
        script.Should().Contain(@"C:\Users\me\AppData\Local\OpenClaw\updates\OpenClaw.exe");
        script.Should().Contain(@"C:\Users\me\AppData\Local\Programs\OpenClaw\OpenClaw.exe");
        script.Should().Contain("Wait-Process");
        script.Should().Contain("Copy-Item");
        script.Should().Contain("Start-Process");
        script.Should().Contain("Remove-Item");
    }

    [Fact]
    public void BuildScript_EscapesSingleQuotes()
    {
        // Windows paths can't contain single quotes, but the escaping
        // function should handle them gracefully regardless.
        var script = LauncherBootstrapApplier.BuildScript(
            stagedFilePath: @"C:\Users\it's me\update.exe",
            targetExePath: @"C:\Program Files\OpenClaw\OpenClaw.exe",
            currentProcessId: 1);
        // The single quote should be doubled inside the PowerShell literal.
        script.Should().Contain("it''s me");
    }

    [Fact]
    public void ScheduleApply_EmptyPath_ReturnsFailure()
    {
        var applier = new LauncherBootstrapApplier(
            () => @"C:\fake\OpenClaw.exe",
            _ => "/tmp/script.ps1",
            _ => null);
        var result = applier.ScheduleApply("");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("BAD_PATH");
    }

    [Fact]
    public void ScheduleApply_NoTargetExe_ReturnsNoTarget()
    {
        var applier = new LauncherBootstrapApplier(
            () => string.Empty,
            _ => "/tmp/script.ps1",
            _ => null);
        var result = applier.ScheduleApply(@"C:\staged\update.exe");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("NO_TARGET");
    }

    [Fact]
    public void ScheduleApply_WriterThrows_ReturnsWriteFailed()
    {
        var applier = new LauncherBootstrapApplier(
            () => @"C:\fake\OpenClaw.exe",
            _ => throw new IOException("disk full"),
            _ => null);
        var result = applier.ScheduleApply(@"C:\staged\update.exe");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("WRITE_FAILED");
    }

    [Fact]
    public void ScheduleApply_LauncherThrows_ReturnsLaunchFailed()
    {
        var applier = new LauncherBootstrapApplier(
            () => @"C:\fake\OpenClaw.exe",
            _ => "/tmp/script.ps1",
            _ => throw new InvalidOperationException("no pwsh"));
        var result = applier.ScheduleApply(@"C:\staged\update.exe");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("LAUNCH_FAILED");
    }

    [Fact]
    public void ScheduleApply_HappyPath_ReturnsSuccessWithScript()
    {
        string? capturedScript = null;
        string? capturedLaunchPath = null;
        var applier = new LauncherBootstrapApplier(
            () => @"C:\Programs\OpenClaw\OpenClaw.exe",
            content => { capturedScript = content; return "/tmp/helper.ps1"; },
            path => { capturedLaunchPath = path; return 42; });

        var result = applier.ScheduleApply(@"C:\staged\openclaw-2026.5.0.exe");
        result.Ok.Should().BeTrue();
        result.HelperScriptPath.Should().Be("/tmp/helper.ps1");
        result.HelperProcessId.Should().Be(42);
        capturedScript.Should().NotBeNullOrEmpty();
        capturedScript.Should().Contain("openclaw-2026.5.0.exe");
        capturedLaunchPath.Should().Be("/tmp/helper.ps1");
    }

    [Fact]
    public void UpdateApplyResult_Factories()
    {
        var ok = UpdateApplyResult.Success("/path", 10);
        ok.Ok.Should().BeTrue();
        ok.HelperScriptPath.Should().Be("/path");
        ok.HelperProcessId.Should().Be(10);

        var fail = UpdateApplyResult.Failure("X", "y");
        fail.Ok.Should().BeFalse();
        fail.ErrorCode.Should().Be("X");
    }
}
