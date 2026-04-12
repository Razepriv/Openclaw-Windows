using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Phase4;

public sealed class HealthClientTests
{
    [Fact]
    public void MethodConstant_IsHealth()
    {
        HealthClient.MethodName.Should().Be("health");
    }

    [Fact]
    public void HealthSnapshot_Failure_FactoryPopulatesFields()
    {
        var snap = HealthSnapshot.Failure("NO_CLIENT", "gateway is not connected");
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("NO_CLIENT");
        snap.ErrorMessage.Should().Be("gateway is not connected");
        snap.Status.Should().BeNull();
    }

    [Fact]
    public void HealthSnapshot_Success_HasOkTrue()
    {
        var snap = new HealthSnapshot { Ok = true, Status = "ok", Version = "2026.4.11" };
        snap.Ok.Should().BeTrue();
        snap.Status.Should().Be("ok");
        snap.Version.Should().Be("2026.4.11");
    }
}
