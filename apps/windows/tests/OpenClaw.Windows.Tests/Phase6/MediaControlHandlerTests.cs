using System.Text.Json.Nodes;
using FluentAssertions;
using OpenClaw.Core.Node;
using OpenClaw.Node.Handlers;

namespace OpenClaw.Windows.Tests.Phase6;

public sealed class MediaControlHandlerDescriptorTests
{
    [Fact]
    public void MediaPlayPause_Descriptor()
    {
        var handler = new MediaPlayPauseHandler();
        handler.Command.Should().Be("media.play_pause");
        handler.Descriptor.Name.Should().Be("media.play_pause");
    }

    [Fact]
    public void MediaNext_Descriptor()
    {
        var handler = new MediaNextHandler();
        handler.Command.Should().Be("media.next");
        handler.Descriptor.Name.Should().Be("media.next");
    }

    [Fact]
    public void MediaPrevious_Descriptor()
    {
        var handler = new MediaPreviousHandler();
        handler.Command.Should().Be("media.previous");
        handler.Descriptor.Name.Should().Be("media.previous");
    }
}

public sealed class FakeMasterVolumeController : IMasterVolumeController
{
    public float? VolumeScalar { get; set; } = 0.5f;
    public bool? MuteState { get; set; } = false;
    public int GetVolumeCalls { get; private set; }
    public int SetVolumeCalls { get; private set; }
    public int GetMuteCalls { get; private set; }
    public int SetMuteCalls { get; private set; }
    public float? LastSetVolume { get; private set; }
    public bool? LastSetMute { get; private set; }
    public bool FailSet { get; set; }

    public float? GetVolumeScalar()
    {
        GetVolumeCalls++;
        return VolumeScalar;
    }

    public bool SetVolumeScalar(float scalar)
    {
        SetVolumeCalls++;
        if (FailSet) return false;
        LastSetVolume = scalar;
        VolumeScalar = Math.Clamp(scalar, 0f, 1f);
        return true;
    }

    public bool? GetMute()
    {
        GetMuteCalls++;
        return MuteState;
    }

    public bool SetMute(bool muted)
    {
        SetMuteCalls++;
        if (FailSet) return false;
        LastSetMute = muted;
        MuteState = muted;
        return true;
    }
}

public sealed class VolumeGetHandlerTests
{
    [Fact]
    public void Constructor_RejectsNullController()
    {
        var act = () => new VolumeGetHandler(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task ReturnsCurrentLevelAndMute()
    {
        var fake = new FakeMasterVolumeController { VolumeScalar = 0.72f, MuteState = false };
        var handler = new VolumeGetHandler(fake);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        result.Value!["level"]!.GetValue<float>().Should().BeApproximately(0.72f, 0.001f);
        result.Value!["muted"]!.GetValue<bool>().Should().BeFalse();
        fake.GetVolumeCalls.Should().Be(1);
        fake.GetMuteCalls.Should().Be(1);
    }

    [Fact]
    public async Task NoEndpoint_ReturnsFailure()
    {
        var fake = new FakeMasterVolumeController { VolumeScalar = null };
        var handler = new VolumeGetHandler(fake);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("NO_ENDPOINT");
    }

    [Fact]
    public async Task MuteNull_DefaultsToFalseInPayload()
    {
        var fake = new FakeMasterVolumeController { VolumeScalar = 0.3f, MuteState = null };
        var handler = new VolumeGetHandler(fake);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        result.Value!["muted"]!.GetValue<bool>().Should().BeFalse();
    }
}

public sealed class VolumeSetHandlerTests
{
    [Fact]
    public async Task MissingLevel_ReturnsBadParams()
    {
        var fake = new FakeMasterVolumeController();
        var handler = new VolumeSetHandler(fake);
        var result = await handler.HandleAsync(new JsonObject(), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
        fake.SetVolumeCalls.Should().Be(0);
    }

    [Fact]
    public async Task NullParams_ReturnsBadParams()
    {
        var fake = new FakeMasterVolumeController();
        var handler = new VolumeSetHandler(fake);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("BAD_PARAMS");
    }

    [Fact]
    public async Task ValidLevel_CallsController()
    {
        var fake = new FakeMasterVolumeController { VolumeScalar = 0.1f };
        var handler = new VolumeSetHandler(fake);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"level":0.77}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        fake.SetVolumeCalls.Should().Be(1);
        fake.LastSetVolume.Should().BeApproximately(0.77f, 0.001f);
    }

    [Fact]
    public async Task ControllerFailure_ReturnsSetFailed()
    {
        var fake = new FakeMasterVolumeController { FailSet = true };
        var handler = new VolumeSetHandler(fake);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"level":0.5}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("SET_FAILED");
    }
}

public sealed class VolumeMuteHandlerTests
{
    [Fact]
    public async Task ExplicitMuted_Applied()
    {
        var fake = new FakeMasterVolumeController { MuteState = false };
        var handler = new VolumeMuteHandler(fake);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"muted":true}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        fake.LastSetMute.Should().BeTrue();
        fake.MuteState.Should().BeTrue();
        result.Value!["muted"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task ExplicitUnmute_Applied()
    {
        var fake = new FakeMasterVolumeController { MuteState = true };
        var handler = new VolumeMuteHandler(fake);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"muted":false}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        fake.LastSetMute.Should().BeFalse();
        fake.MuteState.Should().BeFalse();
    }

    [Fact]
    public async Task NoArg_TogglesFromCurrentState()
    {
        var fake = new FakeMasterVolumeController { MuteState = false };
        var handler = new VolumeMuteHandler(fake);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeTrue();
        fake.LastSetMute.Should().BeTrue();
        fake.MuteState.Should().BeTrue();
    }

    [Fact]
    public async Task Toggle_WithNullCurrent_ReturnsNoEndpoint()
    {
        var fake = new FakeMasterVolumeController { MuteState = null };
        var handler = new VolumeMuteHandler(fake);
        var result = await handler.HandleAsync(null, new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("NO_ENDPOINT");
    }

    [Fact]
    public async Task ControllerFailure_ReturnsSetFailed()
    {
        var fake = new FakeMasterVolumeController { FailSet = true };
        var handler = new VolumeMuteHandler(fake);
        var result = await handler.HandleAsync(JsonNode.Parse("""{"muted":true}"""), new NodeCommandContext { RequestId = "r" }, CancellationToken.None);
        result.Ok.Should().BeFalse();
        result.Error!.Code.Should().Be("SET_FAILED");
    }
}
