using System.Text.Json.Serialization;

namespace OpenClaw.Core.Memory;

/// <summary>
/// Phase 13 persisted config for the Obsidian memory vault sync.
/// Lives on <c>OpenClawConfig.Node.MemoryVault</c>. When
/// <see cref="Enabled"/> is true the tray periodically pulls the
/// dream diary from the gateway and writes Obsidian-compatible
/// markdown files to <see cref="VaultPath"/>.
/// </summary>
public sealed class MemoryVaultConfig
{
    /// <summary>If true, periodic sync is active.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    /// <summary>
    /// Absolute path to the Obsidian vault root. Daily notes land under
    /// <c>VaultPath/Daily/</c> and Memory Palace pages under
    /// <c>VaultPath/Memory Palace/</c>.
    /// </summary>
    [JsonPropertyName("vaultPath")]
    public string VaultPath { get; set; } = DefaultVaultPath();

    /// <summary>Sync interval in minutes. Default 30.</summary>
    [JsonPropertyName("syncIntervalMinutes")]
    public double SyncIntervalMinutes { get; set; } = 30;

    public MemoryVaultConfig Clone() => new()
    {
        Enabled = Enabled,
        VaultPath = VaultPath,
        SyncIntervalMinutes = SyncIntervalMinutes,
    };

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(VaultPath))
        {
            VaultPath = DefaultVaultPath();
        }
        if (SyncIntervalMinutes < 5) SyncIntervalMinutes = 5;
        if (SyncIntervalMinutes > 1440) SyncIntervalMinutes = 1440;
    }

    public static string DefaultVaultPath()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, "OpenClaw Vault");
    }
}
