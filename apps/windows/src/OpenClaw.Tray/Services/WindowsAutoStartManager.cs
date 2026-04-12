using System.IO;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace OpenClaw.Tray.Services;

/// <summary>
/// Phase 11: registers OpenClaw in <c>HKCU\Software\Microsoft\Windows\
/// CurrentVersion\Run</c> so it launches when the current user signs
/// in. HKCU (not HKLM) means no admin prompt is needed — the
/// registration only affects the user running the tray.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAutoStartManager : IAutoStartManager
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "OpenClaw";

    private readonly ILogger<WindowsAutoStartManager>? _logger;
    private readonly Func<string> _executableResolver;

    public WindowsAutoStartManager(ILogger<WindowsAutoStartManager>? logger = null)
        : this(DefaultExecutableResolver, logger)
    {
    }

    /// <summary>Constructor for tests — inject a custom executable resolver.</summary>
    public WindowsAutoStartManager(Func<string> executableResolver, ILogger<WindowsAutoStartManager>? logger = null)
    {
        _executableResolver = executableResolver ?? throw new ArgumentNullException(nameof(executableResolver));
        _logger = logger;
    }

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            if (key is null) return false;
            var value = key.GetValue(ValueName) as string;
            return !string.IsNullOrEmpty(value);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Phase 11: IsEnabled read failed");
            return false;
        }
    }

    public void Enable()
    {
        var executable = _executableResolver();
        if (string.IsNullOrWhiteSpace(executable))
        {
            throw new InvalidOperationException("Could not resolve current executable path");
        }
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Could not open HKCU Run key");
        // Wrap the path in quotes so a Program Files install path with
        // spaces is still passed as a single argument to the shell.
        key.SetValue(ValueName, $"\"{executable}\"", RegistryValueKind.String);
    }

    public void Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return;
            if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Phase 11: Disable failed");
            throw;
        }
    }

    /// <summary>
    /// Default resolver returns the current process's main module path,
    /// or falls back to the Tray assembly location. Exposed so tests can
    /// assert the quoting behavior without mocking the whole Process.
    /// </summary>
    public static string DefaultExecutableResolver()
    {
        try
        {
            var proc = System.Diagnostics.Process.GetCurrentProcess();
            var path = proc.MainModule?.FileName;
            if (!string.IsNullOrEmpty(path)) return path!;
        }
        catch { /* fall through */ }

        // Phase 11 single-file publish: Assembly.Location is empty, so
        // derive the path from AppContext.BaseDirectory + the fixed exe
        // name. This matches the publish output (OpenClaw.exe) and
        // avoids the IL3000 warning from referencing Assembly.Location.
        var baseDir = AppContext.BaseDirectory;
        if (!string.IsNullOrEmpty(baseDir))
        {
            return Path.Combine(baseDir, "OpenClaw.exe");
        }
        return "OpenClaw.exe";
    }
}
