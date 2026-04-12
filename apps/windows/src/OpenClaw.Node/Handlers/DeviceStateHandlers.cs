using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenClaw.Core.Node;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// <c>battery.status</c> — return battery level + charging state via
/// <c>GetSystemPowerStatus</c>. Desktops without a battery report
/// <c>present:false</c> so the agent can distinguish "no battery" from
/// "unknown state".
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BatteryStatusHandler : INodeCommandHandler
{
    public string Command => "battery.status";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "battery.status",
        Description = "Report battery level, charging state, and remaining runtime.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        if (!NativeMethods.GetSystemPowerStatus(out var status))
        {
            var code = Marshal.GetLastWin32Error();
            return Task.FromResult(NodeInvokeResult.Failure("POWER_STATUS_FAILED", $"GetSystemPowerStatus failed (last error {code})"));
        }

        var snapshot = BuildSnapshot(
            status.ACLineStatus,
            status.BatteryFlag,
            status.BatteryLifePercent,
            status.BatteryLifeTime);
        var payload = JsonSerializer.SerializeToNode(snapshot, ProtocolJson.Options);
        return Task.FromResult(NodeInvokeResult.Success(payload));
    }

    /// <summary>
    /// Pure conversion from the <c>GetSystemPowerStatus</c> raw fields to
    /// the agent-facing <see cref="BatteryStatusResult"/>. Factored out so
    /// unit tests can exercise every branch without touching P/Invoke, and
    /// keeps the native struct type internal to the Node project.
    /// </summary>
    public static BatteryStatusResult BuildSnapshot(
        byte acLineStatus,
        byte batteryFlag,
        byte batteryLifePercent,
        int batteryLifeTime)
    {
        // BatteryFlag bit 7 = "no system battery"
        const byte NoBattery = 128;
        // BatteryLifePercent 255 = unknown
        const byte UnknownPercent = 255;

        var present = (batteryFlag & NoBattery) == 0;
        double? level = batteryLifePercent == UnknownPercent
            ? null
            : batteryLifePercent / 100.0;
        var charging = acLineStatus == 1;
        int? remainingSeconds = batteryLifeTime == -1 ? null : batteryLifeTime;

        return new BatteryStatusResult
        {
            Present = present,
            Level = level,
            Charging = charging,
            RemainingSeconds = remainingSeconds,
            AcLineStatus = acLineStatus,
            BatteryFlag = batteryFlag,
        };
    }

    public sealed class BatteryStatusResult
    {
        [JsonPropertyName("present")]
        public required bool Present { get; init; }

        [JsonPropertyName("level")]
        public double? Level { get; init; }

        [JsonPropertyName("charging")]
        public required bool Charging { get; init; }

        [JsonPropertyName("remainingSeconds")]
        public int? RemainingSeconds { get; init; }

        [JsonPropertyName("acLineStatus")]
        public required byte AcLineStatus { get; init; }

        [JsonPropertyName("batteryFlag")]
        public required byte BatteryFlag { get; init; }
    }
}

/// <summary>
/// <c>network.info</c> — enumerate active network interfaces with their
/// operational status, IP addresses, and default-gateway presence.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NetworkInfoHandler : INodeCommandHandler
{
    public string Command => "network.info";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "network.info",
        Description = "Enumerate active network interfaces and their IP addresses.",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var interfaces = NetworkInterface.GetAllNetworkInterfaces();
            var list = new List<NetworkInterfaceInfo>(interfaces.Length);
            foreach (var nic in interfaces)
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                var ipProps = nic.GetIPProperties();
                var v4 = new List<string>();
                var v6 = new List<string>();
                foreach (var addr in ipProps.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    {
                        v4.Add(addr.Address.ToString());
                    }
                    else if (addr.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                    {
                        v6.Add(addr.Address.ToString());
                    }
                }
                var gateway = string.Empty;
                if (ipProps.GatewayAddresses.Count > 0)
                {
                    gateway = ipProps.GatewayAddresses[0].Address.ToString();
                }

                list.Add(new NetworkInterfaceInfo
                {
                    Name = nic.Name,
                    Description = nic.Description,
                    InterfaceType = nic.NetworkInterfaceType.ToString(),
                    MacAddress = nic.GetPhysicalAddress().ToString(),
                    Ipv4 = v4,
                    Ipv6 = v6,
                    Gateway = string.IsNullOrEmpty(gateway) ? null : gateway,
                    SpeedBps = nic.Speed,
                });
            }

            var payload = JsonSerializer.SerializeToNode(new NetworkInfoResult
            {
                Interfaces = list,
                HostName = Environment.MachineName,
                DomainName = IPGlobalProperties.GetIPGlobalProperties().DomainName,
            }, ProtocolJson.Options);
            return Task.FromResult(NodeInvokeResult.Success(payload));
        }
        catch (Exception ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("NETWORK_INFO_FAILED", ex.Message));
        }
    }

    public sealed class NetworkInfoResult
    {
        [JsonPropertyName("hostName")]
        public required string HostName { get; init; }

        [JsonPropertyName("domainName")]
        public string? DomainName { get; init; }

        [JsonPropertyName("interfaces")]
        public required List<NetworkInterfaceInfo> Interfaces { get; init; }
    }

    public sealed class NetworkInterfaceInfo
    {
        [JsonPropertyName("name")]
        public required string Name { get; init; }

        [JsonPropertyName("description")]
        public required string Description { get; init; }

        [JsonPropertyName("interfaceType")]
        public required string InterfaceType { get; init; }

        [JsonPropertyName("macAddress")]
        public required string MacAddress { get; init; }

        [JsonPropertyName("ipv4")]
        public required List<string> Ipv4 { get; init; }

        [JsonPropertyName("ipv6")]
        public required List<string> Ipv6 { get; init; }

        [JsonPropertyName("gateway")]
        public string? Gateway { get; init; }

        [JsonPropertyName("speedBps")]
        public required long SpeedBps { get; init; }
    }
}

/// <summary>
/// <c>idle.get</c> — report how long the user has been idle (no keyboard
/// or mouse input) in seconds via <c>GetLastInputInfo</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class IdleGetHandler : INodeCommandHandler
{
    public string Command => "idle.get";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "idle.get",
        Description = "Return idle time (seconds since last keyboard/mouse input).",
        Interactive = false,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        var info = new NativeMethods.LASTINPUTINFO
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.LASTINPUTINFO>(),
        };
        if (!NativeMethods.GetLastInputInfo(ref info))
        {
            return Task.FromResult(NodeInvokeResult.Failure("IDLE_FAILED", "GetLastInputInfo returned false"));
        }

        var tickNow = NativeMethods.GetTickCount();
        var idleMs = ComputeIdleMs(tickNow, info.dwTime);
        var payload = JsonSerializer.SerializeToNode(new IdleResult
        {
            IdleSeconds = idleMs / 1000.0,
            IdleMs = idleMs,
        }, ProtocolJson.Options);
        return Task.FromResult(NodeInvokeResult.Success(payload));
    }

    /// <summary>
    /// Compute idle milliseconds from a tick "now" and the tick value
    /// reported by <c>GetLastInputInfo</c>. Handles 32-bit tick rollover
    /// by treating the subtraction as unsigned.
    /// </summary>
    public static long ComputeIdleMs(uint tickNow, uint lastInputTick)
    {
        // Both are 32-bit unsigned counters that roll over every ~49.7 days.
        // Subtracting as uint gives the correct wrap-safe delta.
        var delta = unchecked(tickNow - lastInputTick);
        return delta;
    }

    public sealed class IdleResult
    {
        [JsonPropertyName("idleSeconds")]
        public required double IdleSeconds { get; init; }

        [JsonPropertyName("idleMs")]
        public required long IdleMs { get; init; }
    }
}
