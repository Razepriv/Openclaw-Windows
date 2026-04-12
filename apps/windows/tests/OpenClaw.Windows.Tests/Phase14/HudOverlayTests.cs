using System.Runtime.Versioning;
using FluentAssertions;
using OpenClaw.Tray.Windows;

namespace OpenClaw.Windows.Tests.Phase14;

/// <summary>
/// Phase 14 descriptor/config tests for <see cref="HudOverlayWindow"/>.
/// The HUD is a WPF window that cannot run headless in unit tests, so these
/// tests validate constants, type existence, and configuration rather than
/// instantiating the window.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class HudOverlayTests
{
    [Fact]
    public void RefreshInterval_IsReasonable()
    {
        // The refresh interval should be between 1 and 60 seconds for a live HUD.
        HudOverlayWindow.RefreshIntervalSeconds.Should().BeGreaterOrEqualTo(1);
        HudOverlayWindow.RefreshIntervalSeconds.Should().BeLessOrEqualTo(60);
    }

    [Fact]
    public void RefreshInterval_IsFiveSeconds()
    {
        HudOverlayWindow.RefreshIntervalSeconds.Should().Be(5);
    }

    [Fact]
    public void EdgeMargin_IsPositive()
    {
        HudOverlayWindow.EdgeMargin.Should().BeGreaterThan(0);
    }

    [Fact]
    public void HudOverlayWindow_TypeExists()
    {
        var type = typeof(HudOverlayWindow);
        type.Should().NotBeNull();
        type.FullName.Should().Be("OpenClaw.Tray.Windows.HudOverlayWindow");
    }

    [Fact]
    public void HudOverlayWindow_IsPartialClass()
    {
        // The XAML generates a partial class. Verify the type inherits from Window.
        typeof(HudOverlayWindow).BaseType!.Name.Should().Be("Window");
    }

    [Fact]
    public void HudOverlayWindow_HasSupportedOSPlatformAttribute()
    {
        var attrs = typeof(HudOverlayWindow).GetCustomAttributes(
            typeof(SupportedOSPlatformAttribute), inherit: false);
        attrs.Should().NotBeEmpty("HudOverlayWindow should be decorated with [SupportedOSPlatform]");
    }

    [Fact]
    public void HudOverlayWindow_ConstructorRequiresThreeDependencies()
    {
        // The HUD requires GatewayConnectionService, MemoryVaultSyncService, and ILogger.
        var ctors = typeof(HudOverlayWindow).GetConstructors();
        ctors.Should().HaveCount(1);
        var parameters = ctors[0].GetParameters();
        parameters.Should().HaveCount(3);
        parameters[0].ParameterType.Name.Should().Be("GatewayConnectionService");
        parameters[1].ParameterType.Name.Should().Be("MemoryVaultSyncService");
        parameters[2].ParameterType.Name.Should().Contain("ILogger");
    }
}
