using OpenClaw.Core.Config;

namespace OpenClaw.Core.Remote;

/// <summary>
/// Transport-agnostic operations over the list of stored gateway profiles.
/// The concrete <see cref="GatewayProfileStore"/> persists through
/// <see cref="ConfigStore"/>; unit tests substitute a plain in-memory
/// implementation.
/// </summary>
public interface IGatewayProfileStore
{
    /// <summary>Return every persisted profile (always includes a "local" default).</summary>
    IReadOnlyList<GatewayProfile> List();

    /// <summary>Return the currently active profile (falls back to the first known local).</summary>
    GatewayProfile GetActive();

    /// <summary>Add a new profile. Generates an id if <paramref name="profile"/>'s id is blank.</summary>
    GatewayProfile Add(GatewayProfile profile);

    /// <summary>Replace an existing profile by id. Returns true if a profile was updated.</summary>
    bool Update(GatewayProfile profile);

    /// <summary>Remove a profile by id. Returns true if a profile was removed.</summary>
    bool Remove(string profileId);

    /// <summary>Set the active profile id. Returns true on success.</summary>
    bool SetActive(string profileId);
}

/// <summary>
/// Concrete profile store that persists through <see cref="ConfigStore"/>.
/// The profile list is stored inside the generic
/// <see cref="OpenClawConfig.AdditionalProperties"/> bag under the
/// <c>"profiles"</c> key to avoid requiring a config schema change that
/// would break round-tripping with the macOS app; the active profile id
/// lives under <c>"activeProfileId"</c>.
///
/// On first access the store runs an automatic migration: if no profiles
/// key is present, a single <c>"local"</c> profile is created from the
/// existing top-level <see cref="GatewayConfig"/> values. This preserves
/// every Phase 1 user's gateway connection without prompting.
/// </summary>
public sealed class GatewayProfileStore : IGatewayProfileStore
{
    private readonly ConfigStore _configStore;
    private readonly object _lock = new();

    public GatewayProfileStore(ConfigStore configStore)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
    }

    public IReadOnlyList<GatewayProfile> List()
    {
        lock (_lock)
        {
            var config = _configStore.Load();
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            return snapshot.Profiles;
        }
    }

    public GatewayProfile GetActive()
    {
        lock (_lock)
        {
            var config = _configStore.Load();
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            return snapshot.FindActive();
        }
    }

    public GatewayProfile Add(GatewayProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        lock (_lock)
        {
            var config = _configStore.Load();
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            var prepared = profile.Clone();
            if (string.IsNullOrWhiteSpace(prepared.Id))
            {
                prepared.Id = Guid.NewGuid().ToString("N");
            }
            snapshot.Profiles = snapshot.Profiles.Where(p => p.Id != prepared.Id).Append(prepared).ToList();
            GatewayProfileSerialization.SaveIntoConfig(config, snapshot);
            _configStore.Save(config);
            return prepared;
        }
    }

    public bool Update(GatewayProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (string.IsNullOrWhiteSpace(profile.Id)) return false;
        lock (_lock)
        {
            var config = _configStore.Load();
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            var index = snapshot.Profiles.ToList().FindIndex(p => p.Id == profile.Id);
            if (index < 0) return false;
            var list = snapshot.Profiles.ToList();
            list[index] = profile.Clone();
            snapshot.Profiles = list;
            GatewayProfileSerialization.SaveIntoConfig(config, snapshot);
            _configStore.Save(config);
            return true;
        }
    }

    public bool Remove(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return false;
        lock (_lock)
        {
            var config = _configStore.Load();
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            var before = snapshot.Profiles.Count;
            snapshot.Profiles = snapshot.Profiles.Where(p => p.Id != profileId).ToList();
            if (snapshot.Profiles.Count == before) return false;
            // Removing the active profile falls back to the first remaining entry.
            if (snapshot.ActiveProfileId == profileId)
            {
                snapshot.ActiveProfileId = snapshot.Profiles.FirstOrDefault()?.Id;
            }
            GatewayProfileSerialization.SaveIntoConfig(config, snapshot);
            _configStore.Save(config);
            return true;
        }
    }

    public bool SetActive(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return false;
        lock (_lock)
        {
            var config = _configStore.Load();
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            if (snapshot.Profiles.All(p => p.Id != profileId)) return false;
            snapshot.ActiveProfileId = profileId;
            GatewayProfileSerialization.SaveIntoConfig(config, snapshot);
            _configStore.Save(config);
            return true;
        }
    }
}
