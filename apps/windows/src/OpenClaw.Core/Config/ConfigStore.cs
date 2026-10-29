using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Remote;
using OpenClaw.Core.Security;
using OpenClaw.Protocol;

namespace OpenClaw.Core.Config;

/// <summary>
/// Loads and saves <see cref="OpenClawConfig"/> from disk.
/// The default path is <c>%USERPROFILE%\.openclaw\openclaw.json</c>.
/// Writes are atomic: a temporary sibling file is flushed then renamed.
/// Phase 10 adds optional <see cref="ISecretProtector"/> integration so
/// gateway tokens/passwords round-trip through DPAPI envelopes without
/// any caller needing to know about encryption.
/// </summary>
public sealed class ConfigStore
{
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".openclaw");

    public static string DefaultPath => Path.Combine(DefaultDirectory, "openclaw.json");

    /// <summary>
    /// Sidecar file for Windows-only node config. Kept separate from
    /// openclaw.json so the gateway never sees the "node" key (its schema
    /// rejects unknown root-level keys).
    /// </summary>
    public static string NodeSidecarPath => Path.Combine(DefaultDirectory, "openclaw-windows.json");

    private readonly string _path;
    private readonly ILogger<ConfigStore> _logger;
    private readonly ISecretProtector? _protector;

    public ConfigStore(string? path = null, ILogger<ConfigStore>? logger = null, ISecretProtector? protector = null)
    {
        _path = path ?? DefaultPath;
        _logger = logger ?? NullLogger<ConfigStore>.Instance;
        _protector = protector;
    }

    public string FilePath => _path;

    /// <summary>Returns <c>true</c> if the config file exists on disk.</summary>
    public bool Exists() => File.Exists(_path);

    /// <summary>
    /// Load the config file, returning a fresh default instance if the file is missing.
    /// Throws <see cref="ConfigLoadException"/> on malformed JSON or IO failure.
    /// </summary>
    public OpenClawConfig Load()
    {
        if (!File.Exists(_path))
        {
            _logger.LogInformation("Config file {Path} not found, using defaults", _path);
            return new OpenClawConfig();
        }

        string json;
        try
        {
            json = File.ReadAllText(_path);
        }
        catch (IOException ex)
        {
            throw new ConfigLoadException($"Failed to read config file {_path}", ex);
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            return new OpenClawConfig();
        }

        OpenClawConfig config;
        try
        {
            config = JsonSerializer.Deserialize<OpenClawConfig>(json, ProtocolJson.Options)
                ?? new OpenClawConfig();
        }
        catch (JsonException ex)
        {
            throw new ConfigLoadException($"Invalid JSON in {_path}: {ex.Message}", ex);
        }

        // Phase 10: if a protector is wired, decrypt any protected
        // gateway credentials before handing the config back to callers.
        // Plaintext values (Phase 1 back-compat) are returned unchanged
        // and the next Save() will re-protect them.
        if (_protector is not null)
        {
            try
            {
                DecryptInPlace(config);
            }
            catch (SecretProtectorException ex)
            {
                _logger.LogWarning(ex, "Failed to decrypt gateway credentials; returning as-is");
            }
        }

        // Load Windows node config from sidecar file. If the sidecar doesn't
        // exist yet, migrate from the legacy "node" key in AdditionalProperties
        // (written by older versions of the Windows app into openclaw.json).
        config.Node = LoadNodeConfig(config);

        return config;
    }

    /// <summary>
    /// Atomically write the config to disk. Existing content is preserved on crash:
    /// we write to a sibling <c>.tmp</c> file first and <see cref="File.Move(string, string, bool)"/>
    /// into place.
    /// </summary>
    public void Save(OpenClawConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Phase 10: protect credentials before serializing so the JSON
        // written to disk never contains plaintext tokens. Mutate a
        // clone so the caller's in-memory instance keeps decrypted
        // values usable for an immediate reconnect.
        OpenClawConfig toSerialize = config;
        if (_protector is not null)
        {
            toSerialize = config.Clone();
            EncryptInPlace(toSerialize);
        }

        var tempPath = _path + ".tmp";
        var json = JsonSerializer.Serialize(toSerialize, ProtocolJson.IndentedOptions);

        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _path, overwrite: true);
        }
        catch (IOException ex)
        {
            throw new ConfigLoadException($"Failed to write config file {_path}", ex);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best-effort cleanup */ }
            }
        }

        // Save Windows-only node config to the sidecar file so it never
        // appears in openclaw.json (the gateway rejects unknown root keys).
        SaveNodeConfig(config.Node);
    }

    private NodeConfig LoadNodeConfig(OpenClawConfig mainConfig)
    {
        // 1. Try the sidecar file first.
        var sidecar = NodeSidecarPath;
        if (File.Exists(sidecar))
        {
            try
            {
                var json = File.ReadAllText(sidecar);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    return JsonSerializer.Deserialize<NodeConfig>(json, ProtocolJson.Options)
                        ?? new NodeConfig();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read node sidecar {Path}; using defaults", sidecar);
            }
        }

        // 2. Migration: the old format stored node config inside openclaw.json
        //    under the "node" key. JsonExtensionData captures it — extract,
        //    save to the sidecar, and remove from AdditionalProperties so the
        //    gateway never sees it again.
        if (mainConfig.AdditionalProperties.TryGetValue("node", out var nodeElement))
        {
            mainConfig.AdditionalProperties.Remove("node");
            try
            {
                var migrated = nodeElement.Deserialize<NodeConfig>(ProtocolJson.Options)
                    ?? new NodeConfig();
                SaveNodeConfig(migrated);
                _logger.LogInformation("Migrated node config from openclaw.json to openclaw-windows.json");
                return migrated;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to migrate node config from AdditionalProperties");
            }
        }

        return new NodeConfig();
    }

    private void SaveNodeConfig(NodeConfig node)
    {
        var sidecar = NodeSidecarPath;
        var tempPath = sidecar + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(sidecar);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            var json = JsonSerializer.Serialize(node, ProtocolJson.IndentedOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, sidecar, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to save node config to {Path}", sidecar);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best-effort */ }
            }
        }
    }

    private void DecryptInPlace(OpenClawConfig config)
    {
        if (_protector is null) return;

        // Top-level Phase 1 gateway credentials.
        config.Gateway.Token = DecryptOrPassThrough(config.Gateway.Token);
        config.Gateway.Password = DecryptOrPassThrough(config.Gateway.Password);

        // Phase 10 bug fix: profile-level credentials persisted by the
        // Phase 7 GatewayProfileStore live inside AdditionalProperties
        // and were previously bypassed by the encryption path. Walk the
        // profile list, decrypt each token/password, and re-persist so
        // the returned config has plaintext values the connection loop
        // can dial with.
        try
        {
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            var anyChanged = false;
            foreach (var profile in snapshot.Profiles)
            {
                var decryptedToken = DecryptOrPassThrough(profile.Token);
                if (!ReferenceEquals(decryptedToken, profile.Token))
                {
                    profile.Token = decryptedToken;
                    anyChanged = true;
                }
                var decryptedPw = DecryptOrPassThrough(profile.Password);
                if (!ReferenceEquals(decryptedPw, profile.Password))
                {
                    profile.Password = decryptedPw;
                    anyChanged = true;
                }
            }
            if (anyChanged)
            {
                GatewayProfileSerialization.SaveIntoConfig(config, snapshot);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Phase 10: failed to decrypt profile-level credentials");
        }
    }

    private void EncryptInPlace(OpenClawConfig config)
    {
        if (_protector is null) return;

        // Top-level Phase 1 gateway credentials.
        if (!string.IsNullOrEmpty(config.Gateway.Token) && !_protector.IsProtected(config.Gateway.Token))
        {
            config.Gateway.Token = _protector.Protect(config.Gateway.Token!);
        }
        if (!string.IsNullOrEmpty(config.Gateway.Password) && !_protector.IsProtected(config.Gateway.Password))
        {
            config.Gateway.Password = _protector.Protect(config.Gateway.Password!);
        }

        // Phase 10 bug fix: profile-level credentials.
        try
        {
            var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
            var anyChanged = false;
            foreach (var profile in snapshot.Profiles)
            {
                if (!string.IsNullOrEmpty(profile.Token) && !_protector.IsProtected(profile.Token))
                {
                    profile.Token = _protector.Protect(profile.Token!);
                    anyChanged = true;
                }
                if (!string.IsNullOrEmpty(profile.Password) && !_protector.IsProtected(profile.Password))
                {
                    profile.Password = _protector.Protect(profile.Password!);
                    anyChanged = true;
                }
            }
            if (anyChanged)
            {
                GatewayProfileSerialization.SaveIntoConfig(config, snapshot);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Phase 10: failed to encrypt profile-level credentials");
        }
    }

    private string? DecryptOrPassThrough(string? value)
    {
        if (_protector is null || string.IsNullOrEmpty(value)) return value;
        if (!_protector.IsProtected(value)) return value;
        return _protector.Unprotect(value!);
    }
}

/// <summary>
/// Thrown when the config file cannot be read or parsed.
/// </summary>
public sealed class ConfigLoadException : Exception
{
    public ConfigLoadException(string message) : base(message) { }
    public ConfigLoadException(string message, Exception innerException) : base(message, innerException) { }
}
