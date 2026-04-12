using System.Text.Json;
using OpenClaw.Core.Config;

namespace OpenClaw.Core.Remote;

/// <summary>
/// Pure reader/writer that projects a list of <see cref="GatewayProfile"/>s
/// and the active id into/out of an <see cref="OpenClawConfig"/>. Split out
/// from <see cref="GatewayProfileStore"/> so unit tests can drive the
/// migration logic directly without touching a temp file.
/// </summary>
public static class GatewayProfileSerialization
{
    internal const string ProfilesKey = "profiles";
    internal const string ActiveProfileKey = "activeProfileId";

    /// <summary>
    /// Snapshot returned from <see cref="LoadFromConfig"/>. Every snapshot
    /// contains at least one profile — the Phase 1 migration creates a
    /// "local" default from the existing <see cref="GatewayConfig"/> when
    /// no profiles are persisted.
    /// </summary>
    public sealed class Snapshot
    {
        public required IReadOnlyList<GatewayProfile> Profiles { get; set; }
        public string? ActiveProfileId { get; set; }

        /// <summary>Return the active profile or the first profile if none is set / active id is stale.</summary>
        public GatewayProfile FindActive()
        {
            if (!string.IsNullOrEmpty(ActiveProfileId))
            {
                var hit = Profiles.FirstOrDefault(p => p.Id == ActiveProfileId);
                if (hit is not null) return hit;
            }
            return Profiles[0];
        }
    }

    public static Snapshot LoadFromConfig(OpenClawConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var profiles = TryReadProfiles(config);
        if (profiles.Count == 0)
        {
            // Phase 1 back-compat: synthesize a "local" profile from the
            // top-level gateway fields. The user's existing host/port/TLS
            // keeps working; migrating into the profiles list happens on
            // the first explicit save by this store.
            profiles = new List<GatewayProfile>
            {
                MaterializeLocalFromGateway(config.Gateway),
            };
        }
        var activeId = TryReadActiveId(config) ?? profiles[0].Id;
        return new Snapshot
        {
            Profiles = profiles,
            ActiveProfileId = activeId,
        };
    }

    public static void SaveIntoConfig(OpenClawConfig config, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(snapshot);

        // Serialize the profiles list as a JSON array and stuff it into
        // AdditionalProperties. Round-trip through System.Text.Json so the
        // values inside AdditionalProperties are real JsonElement trees,
        // not bespoke types System.Text.Json doesn't know how to emit.
        var profilesJson = JsonSerializer.Serialize(snapshot.Profiles);
        var profilesElement = JsonDocument.Parse(profilesJson).RootElement.Clone();
        config.AdditionalProperties[ProfilesKey] = profilesElement;

        if (!string.IsNullOrEmpty(snapshot.ActiveProfileId))
        {
            var activeJson = JsonSerializer.Serialize(snapshot.ActiveProfileId);
            var activeElement = JsonDocument.Parse(activeJson).RootElement.Clone();
            config.AdditionalProperties[ActiveProfileKey] = activeElement;
        }
        else
        {
            config.AdditionalProperties.Remove(ActiveProfileKey);
        }

        // Mirror the active profile into the top-level GatewayConfig so
        // the Phase 1 connection path keeps working unchanged. This is the
        // only mutation Save performs on the legacy section.
        var active = snapshot.FindActive();
        config.Gateway.Host = active.Host;
        config.Gateway.Port = active.Port;
        config.Gateway.Tls = active.Tls;
        config.Gateway.Token = active.Token;
        config.Gateway.Password = active.Password;
        config.Gateway.TlsFingerprints = active.TlsFingerprints.ToList();
    }

    public static GatewayProfile MaterializeLocalFromGateway(GatewayConfig gateway)
    {
        return new GatewayProfile
        {
            Id = "local",
            Name = "Local (this machine)",
            Kind = GatewayProfileKinds.Local,
            Host = gateway.Host,
            Port = gateway.Port,
            Tls = gateway.Tls,
            Token = gateway.Token,
            Password = gateway.Password,
            TlsFingerprints = gateway.TlsFingerprints.ToList(),
        };
    }

    private static List<GatewayProfile> TryReadProfiles(OpenClawConfig config)
    {
        if (!config.AdditionalProperties.TryGetValue(ProfilesKey, out var element)) return new List<GatewayProfile>();
        if (element.ValueKind != JsonValueKind.Array) return new List<GatewayProfile>();
        try
        {
            var profiles = JsonSerializer.Deserialize<List<GatewayProfile>>(element.GetRawText());
            return profiles?.Where(p => !string.IsNullOrEmpty(p.Id) && !string.IsNullOrEmpty(p.Name)).ToList()
                ?? new List<GatewayProfile>();
        }
        catch (JsonException)
        {
            return new List<GatewayProfile>();
        }
    }

    private static string? TryReadActiveId(OpenClawConfig config)
    {
        if (!config.AdditionalProperties.TryGetValue(ActiveProfileKey, out var element)) return null;
        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }
}
