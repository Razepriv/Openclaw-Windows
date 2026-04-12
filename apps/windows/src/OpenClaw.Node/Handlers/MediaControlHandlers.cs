using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using NAudio.CoreAudioApi;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// Shared helper for synthesizing a media virtual-key press/release pair
/// via <c>SendInput</c>. Factored out so all three media handlers share
/// the same implementation and tests can assert behavior via a mockable
/// send function.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class MediaKeySender
{
    /// <summary>
    /// Sends a single key-down + key-up event for the given virtual key
    /// code. Returns <c>true</c> if <c>SendInput</c> reported at least one
    /// event was accepted.
    /// </summary>
    public static bool Send(ushort virtualKey)
    {
        var inputs = new NativeMethods.INPUT[2];
        inputs[0].type = NativeMethods.INPUT_KEYBOARD;
        inputs[0].U.ki.wVk = virtualKey;
        inputs[1].type = NativeMethods.INPUT_KEYBOARD;
        inputs[1].U.ki.wVk = virtualKey;
        inputs[1].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;

        var accepted = NativeMethods.SendInput((uint)inputs.Length, inputs, NativeMethods.INPUT.Size);
        return accepted > 0;
    }
}

/// <summary>
/// <c>media.play_pause</c> — toggle media playback via VK_MEDIA_PLAY_PAUSE.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MediaPlayPauseHandler : INodeCommandHandler
{
    public string Command => "media.play_pause";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "media.play_pause",
        Description = "Toggle play/pause on the current media application.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(
            MediaKeySender.Send(NativeMethods.VK_MEDIA_PLAY_PAUSE)
                ? NodeInvokeResult.Success(JsonSerializer.SerializeToNode(new { sent = true }, ProtocolJson.Options))
                : NodeInvokeResult.Failure("SEND_FAILED", "SendInput accepted no events"));
    }
}

/// <summary>
/// <c>media.next</c> — skip to the next track via VK_MEDIA_NEXT_TRACK.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MediaNextHandler : INodeCommandHandler
{
    public string Command => "media.next";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "media.next",
        Description = "Skip to the next media track.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(
            MediaKeySender.Send(NativeMethods.VK_MEDIA_NEXT_TRACK)
                ? NodeInvokeResult.Success(JsonSerializer.SerializeToNode(new { sent = true }, ProtocolJson.Options))
                : NodeInvokeResult.Failure("SEND_FAILED", "SendInput accepted no events"));
    }
}

/// <summary>
/// <c>media.previous</c> — skip to the previous track via VK_MEDIA_PREV_TRACK.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MediaPreviousHandler : INodeCommandHandler
{
    public string Command => "media.previous";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "media.previous",
        Description = "Skip to the previous media track.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(
            MediaKeySender.Send(NativeMethods.VK_MEDIA_PREV_TRACK)
                ? NodeInvokeResult.Success(JsonSerializer.SerializeToNode(new { sent = true }, ProtocolJson.Options))
                : NodeInvokeResult.Failure("SEND_FAILED", "SendInput accepted no events"));
    }
}

/// <summary>
/// Abstraction over the master audio endpoint so volume handlers can be
/// unit-tested without touching real Windows audio.
/// </summary>
public interface IMasterVolumeController
{
    /// <summary>Current master volume in the 0..1 range, or null if the endpoint is unavailable.</summary>
    float? GetVolumeScalar();

    /// <summary>Sets master volume to <paramref name="scalar"/> (clamped into 0..1).</summary>
    bool SetVolumeScalar(float scalar);

    /// <summary>Returns true if the master endpoint is currently muted.</summary>
    bool? GetMute();

    /// <summary>Set mute state.</summary>
    bool SetMute(bool muted);
}

/// <summary>
/// Default <see cref="IMasterVolumeController"/> backed by NAudio's
/// <c>CoreAudioApi</c>. Uses the system's default <c>eMultimedia</c>
/// render endpoint — what Windows treats as "master volume".
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class CoreAudioMasterVolumeController : IMasterVolumeController
{
    public float? GetVolumeScalar()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return device.AudioEndpointVolume.MasterVolumeLevelScalar;
        }
        catch
        {
            return null;
        }
    }

    public bool SetVolumeScalar(float scalar)
    {
        if (float.IsNaN(scalar) || float.IsInfinity(scalar)) return false;
        var clamped = Math.Clamp(scalar, 0f, 1f);
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.MasterVolumeLevelScalar = clamped;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool? GetMute()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return device.AudioEndpointVolume.Mute;
        }
        catch
        {
            return null;
        }
    }

    public bool SetMute(bool muted)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            device.AudioEndpointVolume.Mute = muted;
            return true;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// <c>volume.get</c> — report the current master volume level (0..1) and
/// mute state.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VolumeGetHandler : INodeCommandHandler
{
    private readonly IMasterVolumeController _volume;

    public VolumeGetHandler(IMasterVolumeController volume)
    {
        _volume = volume ?? throw new ArgumentNullException(nameof(volume));
    }

    public string Command => "volume.get";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "volume.get",
        Description = "Report the current master volume level and mute state.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        var level = _volume.GetVolumeScalar();
        var mute = _volume.GetMute();
        if (level is null)
        {
            return Task.FromResult(NodeInvokeResult.Failure("NO_ENDPOINT", "No default audio endpoint is available"));
        }
        var payload = JsonSerializer.SerializeToNode(new VolumeGetResult
        {
            Level = level.Value,
            Muted = mute ?? false,
        }, ProtocolJson.Options);
        return Task.FromResult(NodeInvokeResult.Success(payload));
    }

    internal sealed class VolumeGetResult
    {
        [JsonPropertyName("level")]
        public required float Level { get; init; }

        [JsonPropertyName("muted")]
        public required bool Muted { get; init; }
    }
}

/// <summary>
/// <c>volume.set</c> — set the master volume level to a float in [0, 1].
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VolumeSetHandler : INodeCommandHandler
{
    private readonly IMasterVolumeController _volume;

    public VolumeSetHandler(IMasterVolumeController volume)
    {
        _volume = volume ?? throw new ArgumentNullException(nameof(volume));
    }

    public string Command => "volume.set";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "volume.set",
        Description = "Set the master volume level (0..1).",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        VolumeSetParams? p;
        try
        {
            p = parameters?.Deserialize<VolumeSetParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid volume.set params: {ex.Message}"));
        }

        if (p is null || !p.Level.HasValue)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", "volume.set requires a level"));
        }

        var level = (float)p.Level.Value;
        if (!_volume.SetVolumeScalar(level))
        {
            return Task.FromResult(NodeInvokeResult.Failure("SET_FAILED", "Could not set volume on the default endpoint"));
        }

        var applied = _volume.GetVolumeScalar() ?? Math.Clamp(level, 0f, 1f);
        var payload = JsonSerializer.SerializeToNode(new { level = applied }, ProtocolJson.Options);
        return Task.FromResult(NodeInvokeResult.Success(payload));
    }

    internal sealed class VolumeSetParams
    {
        [JsonPropertyName("level")]
        public double? Level { get; init; }
    }
}

/// <summary>
/// <c>volume.mute</c> — mute or unmute the master endpoint. Accepts an
/// explicit <c>muted: true|false</c> param; if omitted, toggles the
/// current state.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class VolumeMuteHandler : INodeCommandHandler
{
    private readonly IMasterVolumeController _volume;

    public VolumeMuteHandler(IMasterVolumeController volume)
    {
        _volume = volume ?? throw new ArgumentNullException(nameof(volume));
    }

    public string Command => "volume.mute";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "volume.mute",
        Description = "Mute, unmute, or toggle the master endpoint's mute state.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        VolumeMuteParams? p;
        try
        {
            p = parameters?.Deserialize<VolumeMuteParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid volume.mute params: {ex.Message}"));
        }

        bool target;
        if (p?.Muted is bool requested)
        {
            target = requested;
        }
        else
        {
            var current = _volume.GetMute();
            if (current is null)
            {
                return Task.FromResult(NodeInvokeResult.Failure("NO_ENDPOINT", "No default audio endpoint is available"));
            }
            target = !current.Value;
        }

        if (!_volume.SetMute(target))
        {
            return Task.FromResult(NodeInvokeResult.Failure("SET_FAILED", "Could not set mute state on the default endpoint"));
        }

        var payload = JsonSerializer.SerializeToNode(new { muted = target }, ProtocolJson.Options);
        return Task.FromResult(NodeInvokeResult.Success(payload));
    }

    internal sealed class VolumeMuteParams
    {
        [JsonPropertyName("muted")]
        public bool? Muted { get; init; }
    }
}
