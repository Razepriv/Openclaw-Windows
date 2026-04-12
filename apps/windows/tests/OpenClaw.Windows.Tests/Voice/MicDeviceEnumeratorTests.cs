using FluentAssertions;
using OpenClaw.Node.Voice;

namespace OpenClaw.Windows.Tests.Voice;

public sealed class MicDeviceEnumeratorTests
{
    [Fact]
    public void Enumerate_AlwaysIncludesTheDefaultSentinel()
    {
        var list = MicDeviceEnumerator.Enumerate();
        list.Should().NotBeEmpty();
        list[0].Id.Should().Be(MicDeviceEnumerator.DefaultDeviceId);
        list[0].Name.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void ResolveDeviceNumber_DefaultId_ReturnsMinusOne()
    {
        MicDeviceEnumerator.ResolveDeviceNumber(MicDeviceEnumerator.DefaultDeviceId).Should().Be(-1);
        MicDeviceEnumerator.ResolveDeviceNumber(null).Should().Be(-1);
        MicDeviceEnumerator.ResolveDeviceNumber("").Should().Be(-1);
    }

    [Fact]
    public void ResolveDeviceNumber_NumericId_Parses()
    {
        MicDeviceEnumerator.ResolveDeviceNumber("3").Should().Be(3);
    }

    [Fact]
    public void ResolveDeviceNumber_NonNumericId_DefaultsToMinusOne()
    {
        MicDeviceEnumerator.ResolveDeviceNumber("not-a-number").Should().Be(-1);
    }
}
