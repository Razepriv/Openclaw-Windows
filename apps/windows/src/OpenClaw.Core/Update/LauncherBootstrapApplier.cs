using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace OpenClaw.Core.Update;

/// <summary>
/// Phase 12 in-place update apply via a PowerShell launcher helper.
///
/// The flow:
/// 1. We're given an absolute path to a staged artifact (either a
///    self-contained <c>OpenClaw.exe</c> or an installer file).
/// 2. We generate a one-shot PowerShell script under
///    <c>%TEMP%\openclaw-apply-{guid}.ps1</c> that:
///      a) waits for the running OpenClaw.exe PID to exit,
///      b) copies the staged artifact on top of the install path,
///      c) relaunches OpenClaw.exe,
///      d) self-deletes the helper script.
/// 3. We spawn <c>powershell.exe -WindowStyle Hidden -File ...</c>
///    with <c>UseShellExecute=false</c> so the child survives the
///    parent's shutdown.
/// 4. The caller then exits the tray (<c>Application.Current.Shutdown</c>),
///    the helper unblocks, swaps the file, relaunches.
///
/// Pluggable writer and launcher so unit tests can drive the state
/// machine without actually spawning processes or writing to %TEMP%.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LauncherBootstrapApplier : IUpdateApplier
{
    public delegate string ScriptWriter(string scriptContent);
    public delegate int? HelperLauncher(string scriptPath);

    private readonly Func<string> _currentExecutableResolver;
    private readonly ScriptWriter _scriptWriter;
    private readonly HelperLauncher _helperLauncher;

    public LauncherBootstrapApplier()
        : this(DefaultExecutableResolver, DefaultScriptWriter, DefaultHelperLauncher)
    {
    }

    public LauncherBootstrapApplier(
        Func<string> currentExecutableResolver,
        ScriptWriter scriptWriter,
        HelperLauncher helperLauncher)
    {
        _currentExecutableResolver = currentExecutableResolver ?? throw new ArgumentNullException(nameof(currentExecutableResolver));
        _scriptWriter = scriptWriter ?? throw new ArgumentNullException(nameof(scriptWriter));
        _helperLauncher = helperLauncher ?? throw new ArgumentNullException(nameof(helperLauncher));
    }

    public UpdateApplyResult ScheduleApply(string stagedFilePath)
    {
        if (string.IsNullOrWhiteSpace(stagedFilePath))
        {
            return UpdateApplyResult.Failure("BAD_PATH", "stagedFilePath is required");
        }

        var targetExe = _currentExecutableResolver();
        if (string.IsNullOrEmpty(targetExe))
        {
            return UpdateApplyResult.Failure("NO_TARGET", "Could not resolve the current OpenClaw executable path");
        }

        var currentPid = Environment.ProcessId;
        var script = BuildScript(stagedFilePath, targetExe, currentPid);

        string scriptPath;
        try
        {
            scriptPath = _scriptWriter(script);
        }
        catch (Exception ex)
        {
            return UpdateApplyResult.Failure("WRITE_FAILED", ex.Message);
        }

        int? helperPid;
        try
        {
            helperPid = _helperLauncher(scriptPath);
        }
        catch (Exception ex)
        {
            return UpdateApplyResult.Failure("LAUNCH_FAILED", ex.Message);
        }

        return UpdateApplyResult.Success(scriptPath, helperPid);
    }

    /// <summary>
    /// Build the PowerShell helper script that will wait for the tray
    /// to exit, swap files, and relaunch. Public so tests can inspect
    /// the script content without running it.
    /// </summary>
    public static string BuildScript(string stagedFilePath, string targetExePath, int currentProcessId)
    {
        // PowerShell here-string keeps quoting sane. We escape by using
        // single-quoted strings for every injected path. Single quotes
        // inside paths are not valid Windows filename characters so
        // this is safe.
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
        sb.AppendLine($"$targetPid = {currentProcessId}");
        sb.AppendLine($"$stagedFile = '{EscapeSingle(stagedFilePath)}'");
        sb.AppendLine($"$targetExe = '{EscapeSingle(targetExePath)}'");
        sb.AppendLine("$targetDir = Split-Path -Parent $targetExe");
        sb.AppendLine();
        sb.AppendLine("# Wait up to 30s for the tray exe to exit so we can overwrite it.");
        sb.AppendLine("try {");
        sb.AppendLine("    Wait-Process -Id $targetPid -Timeout 30 -ErrorAction SilentlyContinue");
        sb.AppendLine("} catch {}");
        sb.AppendLine();
        sb.AppendLine("# Copy the staged artifact over the running install. Retry a");
        sb.AppendLine("# handful of times in case Windows hasn't released the file handle yet.");
        sb.AppendLine("$copied = $false");
        sb.AppendLine("for ($i = 0; $i -lt 10 -and -not $copied; $i++) {");
        sb.AppendLine("    try {");
        sb.AppendLine("        Copy-Item -Path $stagedFile -Destination $targetExe -Force -ErrorAction Stop");
        sb.AppendLine("        $copied = $true");
        sb.AppendLine("    } catch {");
        sb.AppendLine("        Start-Sleep -Milliseconds 500");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("# Relaunch OpenClaw.");
        sb.AppendLine("if ($copied) {");
        sb.AppendLine("    Start-Process -FilePath $targetExe -WorkingDirectory $targetDir");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("# Remove the staged artifact regardless so the staging dir stays clean.");
        sb.AppendLine("Remove-Item -Path $stagedFile -Force -ErrorAction SilentlyContinue");
        sb.AppendLine();
        sb.AppendLine("# Self-delete this script.");
        sb.AppendLine("Remove-Item -Path $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue");
        return sb.ToString();
    }

    private static string EscapeSingle(string input) => input.Replace("'", "''");

    private static string DefaultExecutableResolver()
    {
        try
        {
            var proc = Process.GetCurrentProcess();
            var path = proc.MainModule?.FileName;
            if (!string.IsNullOrEmpty(path)) return path!;
        }
        catch { /* fall through */ }
        var baseDir = AppContext.BaseDirectory;
        return Path.Combine(baseDir, "OpenClaw.exe");
    }

    private static string DefaultScriptWriter(string scriptContent)
    {
        var path = Path.Combine(Path.GetTempPath(), $"openclaw-apply-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(path, scriptContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }

    private static int? DefaultHelperLauncher(string scriptPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-WindowStyle");
        startInfo.ArgumentList.Add("Hidden");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);

        var proc = Process.Start(startInfo);
        return proc?.Id;
    }
}
