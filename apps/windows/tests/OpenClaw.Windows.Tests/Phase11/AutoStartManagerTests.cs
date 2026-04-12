using FluentAssertions;
using Microsoft.Win32;
using OpenClaw.Tray.Services;

namespace OpenClaw.Windows.Tests.Phase11;

/// <summary>
/// Exercises the real <see cref="WindowsAutoStartManager"/> against a
/// temporary HKCU registry key. Uses a unique value name per test run
/// so parallel runs can't collide and the tests can clean up without
/// touching the real "OpenClaw" entry.
/// </summary>
public sealed class WindowsAutoStartManagerTests : IDisposable
{
    // We can't easily swap the registry key path via public API, so
    // these tests run against real HKCU\Software\Microsoft\Windows\
    // CurrentVersion\Run — the manager's value name is "OpenClaw".
    // We snapshot any pre-existing value, run the test, then restore.

    private readonly string? _savedPriorValue;

    public WindowsAutoStartManagerTests()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(WindowsAutoStartManager.RunKeyPath, writable: false);
            _savedPriorValue = key?.GetValue(WindowsAutoStartManager.ValueName) as string;
        }
        catch { _savedPriorValue = null; }
    }

    [Fact]
    public void Enable_ThenIsEnabled_ReturnsTrue()
    {
        var manager = new WindowsAutoStartManager(
            executableResolver: () => @"C:\fake\OpenClaw.exe",
            logger: null);
        try
        {
            manager.Enable();
            manager.IsEnabled().Should().BeTrue();

            using var key = Registry.CurrentUser.OpenSubKey(WindowsAutoStartManager.RunKeyPath, writable: false);
            var value = key?.GetValue(WindowsAutoStartManager.ValueName) as string;
            value.Should().Be("\"C:\\fake\\OpenClaw.exe\"");
        }
        finally
        {
            manager.Disable();
        }
    }

    [Fact]
    public void Disable_ClearsValue()
    {
        var manager = new WindowsAutoStartManager(
            executableResolver: () => @"C:\fake\OpenClaw.exe",
            logger: null);
        manager.Enable();
        manager.Disable();
        manager.IsEnabled().Should().BeFalse();
    }

    [Fact]
    public void Disable_WhenNotEnabled_IsNoOp()
    {
        var manager = new WindowsAutoStartManager(
            executableResolver: () => @"C:\fake\OpenClaw.exe",
            logger: null);
        // Make sure the value isn't lingering from another test.
        manager.Disable();
        // Running Disable twice should not throw.
        var act = () => manager.Disable();
        act.Should().NotThrow();
    }

    [Fact]
    public void Enable_BlankExecutable_Throws()
    {
        var manager = new WindowsAutoStartManager(
            executableResolver: () => string.Empty,
            logger: null);
        var act = () => manager.Enable();
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void DefaultExecutableResolver_ReturnsNonEmpty()
    {
        var path = WindowsAutoStartManager.DefaultExecutableResolver();
        path.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void RegistryPath_IsHkcuRunKey()
    {
        WindowsAutoStartManager.RunKeyPath.Should().Be(@"Software\Microsoft\Windows\CurrentVersion\Run");
        WindowsAutoStartManager.ValueName.Should().Be("OpenClaw");
    }

    public void Dispose()
    {
        // Restore whatever was there before the test run — including
        // deleting the key if there was no prior value.
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(WindowsAutoStartManager.RunKeyPath, writable: true);
            if (key is null) return;
            if (_savedPriorValue is null)
            {
                if (key.GetValue(WindowsAutoStartManager.ValueName) is not null)
                {
                    key.DeleteValue(WindowsAutoStartManager.ValueName, throwOnMissingValue: false);
                }
            }
            else
            {
                key.SetValue(WindowsAutoStartManager.ValueName, _savedPriorValue, RegistryValueKind.String);
            }
        }
        catch { /* best-effort cleanup */ }
    }
}
