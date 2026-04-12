using System.Runtime.Versioning;
using NAudio.Wave;

namespace OpenClaw.Node.Voice;

/// <summary>
/// Enumerates Windows capture endpoints (microphones) via NAudio's
/// WaveIn legacy interface. Returned ids are stable for a given device number
/// within a single Windows session — suitable for the Settings picker.
/// </summary>
[SupportedOSPlatform("windows")]
public static class MicDeviceEnumerator
{
    /// <summary>Sentinel id representing "default Windows capture device".</summary>
    public const string DefaultDeviceId = "default";

    /// <summary>
    /// Returns every active capture device on the system. The first entry is
    /// always the <see cref="DefaultDeviceId"/> synthetic entry so the picker
    /// has a stable default at position 0.
    /// </summary>
    public static IReadOnlyList<MicDeviceInfo> Enumerate()
    {
        var list = new List<MicDeviceInfo>
        {
            new() { Id = DefaultDeviceId, Name = "Default Windows capture device" },
        };
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            WaveInCapabilities caps;
            try
            {
                caps = WaveInEvent.GetCapabilities(i);
            }
            catch
            {
                continue;
            }
            list.Add(new MicDeviceInfo
            {
                Id = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Name = caps.ProductName,
            });
        }
        return list;
    }

    /// <summary>
    /// Resolves a device id to a NAudio device number. Returns <c>-1</c> for
    /// the default device (or unknown ids).
    /// </summary>
    public static int ResolveDeviceNumber(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id == DefaultDeviceId) return -1;
        return int.TryParse(id, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1;
    }
}

public sealed class MicDeviceInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
}
