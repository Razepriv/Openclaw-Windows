using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Phase4;

public sealed class PairingClientTests
{
    [Fact]
    public void MethodConstants_AreCorrect()
    {
        PairingClient.ListMethod.Should().Be("device.pair.list");
        PairingClient.ApproveMethod.Should().Be("device.pair.approve");
        PairingClient.RejectMethod.Should().Be("device.pair.reject");
        PairingClient.RemoveMethod.Should().Be("device.pair.remove");
    }

    [Fact]
    public void DevicePairListResult_Failure_FactoryPopulatesFields()
    {
        var result = DevicePairListResult.Failure("BAD", "nope");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("BAD");
        result.ErrorMessage.Should().Be("nope");
        result.Pending.Should().BeEmpty();
        result.Paired.Should().BeEmpty();
    }

    [Fact]
    public void DevicePairApproveResult_Failure_Factory()
    {
        var result = DevicePairApproveResult.Failure("NOPE", "no");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("NOPE");
        result.RequestId.Should().BeNull();
    }

    [Fact]
    public void DevicePairOperationResult_FactoriesWork()
    {
        var ok = DevicePairOperationResult.Success("device-1");
        ok.Ok.Should().BeTrue();
        ok.DeviceId.Should().Be("device-1");

        var fail = DevicePairOperationResult.Failure("X", "y");
        fail.Ok.Should().BeFalse();
        fail.ErrorCode.Should().Be("X");
        fail.ErrorMessage.Should().Be("y");
    }

    [Fact]
    public void DevicePairRequestedEvent_EventNameIsCanonical()
    {
        DevicePairRequestedEvent.EventName.Should().Be("device.pair.requested");
    }

    [Fact]
    public void DevicePairResolvedEvent_EventNameIsCanonical()
    {
        DevicePairResolvedEvent.EventName.Should().Be("device.pair.resolved");
    }

    [Fact]
    public void PendingPairingRequest_Defaults()
    {
        var request = new PendingPairingRequest
        {
            RequestId = "r",
            DeviceId = "d",
            PublicKey = "pk",
        };
        request.Silent.Should().BeFalse();
        request.IsRepair.Should().BeFalse();
        request.Ts.Should().Be(0);
    }
}
