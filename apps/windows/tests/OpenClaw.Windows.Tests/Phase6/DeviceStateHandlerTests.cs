using FluentAssertions;
using OpenClaw.Core.Node;
using OpenClaw.Node.Handlers;

namespace OpenClaw.Windows.Tests.Phase6;

public sealed class BatteryStatusHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var handler = new BatteryStatusHandler();
        handler.Command.Should().Be("battery.status");
    }

    [Fact]
    public void BuildSnapshot_DesktopNoBattery()
    {
        // acLine=1 (online), batteryFlag=128 (no battery), percent=255 (unknown), lifeTime=-1 (unknown)
        var result = BatteryStatusHandler.BuildSnapshot(acLineStatus: 1, batteryFlag: 128, batteryLifePercent: 255, batteryLifeTime: -1);
        result.Present.Should().BeFalse();
        result.Level.Should().BeNull();
        result.Charging.Should().BeTrue();
        result.RemainingSeconds.Should().BeNull();
    }

    [Fact]
    public void BuildSnapshot_LaptopPluggedIn_Full()
    {
        // acLine=1, flag=0, percent=100, lifeTime=-1 (only valid while on battery)
        var result = BatteryStatusHandler.BuildSnapshot(1, 0, 100, -1);
        result.Present.Should().BeTrue();
        result.Level.Should().Be(1.0);
        result.Charging.Should().BeTrue();
        result.RemainingSeconds.Should().BeNull();
    }

    [Fact]
    public void BuildSnapshot_LaptopOnBattery_HalfFull()
    {
        var result = BatteryStatusHandler.BuildSnapshot(0, 0, 50, 3600);
        result.Present.Should().BeTrue();
        result.Level.Should().BeApproximately(0.5, 0.001);
        result.Charging.Should().BeFalse();
        result.RemainingSeconds.Should().Be(3600);
    }

    [Fact]
    public void BuildSnapshot_UnknownPercent_ReturnsNullLevel()
    {
        var result = BatteryStatusHandler.BuildSnapshot(0, 0, 255, 1800);
        result.Level.Should().BeNull();
        result.RemainingSeconds.Should().Be(1800);
    }

    [Fact]
    public void BuildSnapshot_AcLineOffline_NotCharging()
    {
        var result = BatteryStatusHandler.BuildSnapshot(0, 0, 20, 600);
        result.Charging.Should().BeFalse();
        result.Level.Should().BeApproximately(0.2, 0.001);
    }

    [Fact]
    public async Task HandleAsync_ReturnsPayloadOnRealMachine()
    {
        // Integration-ish smoke test: GetSystemPowerStatus should always return
        // *something* on any Windows box, even desktops. We accept either a
        // successful payload or a failure envelope — the important thing is no
        // exception escapes.
        var handler = new BatteryStatusHandler();
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        (result.Ok || result.Error?.Code == "POWER_STATUS_FAILED").Should().BeTrue();
    }
}

public sealed class NetworkInfoHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var handler = new NetworkInfoHandler();
        handler.Command.Should().Be("network.info");
    }

    [Fact]
    public async Task HandleAsync_ReturnsPayloadWithHostName()
    {
        var handler = new NetworkInfoHandler();
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        result.Value.Should().NotBeNull();
        result.Value!["hostName"]!.GetValue<string>().Should().NotBeNullOrEmpty();
        result.Value!["interfaces"].Should().NotBeNull();
    }
}

public sealed class IdleGetHandlerTests
{
    [Fact]
    public void Descriptor_IsPopulated()
    {
        var handler = new IdleGetHandler();
        handler.Command.Should().Be("idle.get");
    }

    [Fact]
    public void ComputeIdleMs_Simple()
    {
        IdleGetHandler.ComputeIdleMs(tickNow: 2000, lastInputTick: 500).Should().Be(1500);
    }

    [Fact]
    public void ComputeIdleMs_HandlesRollover()
    {
        // tickNow is a small uint, lastInputTick is near uint.MaxValue,
        // meaning the 32-bit counter rolled over. Unsigned subtraction
        // should still give the correct small positive delta.
        var tickNow = (uint)100;
        var lastInput = (uint)(uint.MaxValue - 200);
        var delta = IdleGetHandler.ComputeIdleMs(tickNow, lastInput);
        delta.Should().Be(301); // wrap distance
    }

    [Fact]
    public void ComputeIdleMs_Zero()
    {
        IdleGetHandler.ComputeIdleMs(1000, 1000).Should().Be(0);
    }

    [Fact]
    public async Task HandleAsync_ReturnsIdleSeconds()
    {
        var handler = new IdleGetHandler();
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        result.Value!["idleSeconds"]!.GetValue<double>().Should().BeGreaterThanOrEqualTo(0);
        result.Value!["idleMs"]!.GetValue<long>().Should().BeGreaterThanOrEqualTo(0);
    }
}
