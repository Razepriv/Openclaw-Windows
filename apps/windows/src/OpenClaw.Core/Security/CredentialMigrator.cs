using OpenClaw.Core.Config;
using OpenClaw.Core.Remote;

namespace OpenClaw.Core.Security;

/// <summary>
/// Phase 10: when the Phase 1 config is loaded, re-protect any
/// plain-text gateway credentials through the injected
/// <see cref="ISecretProtector"/> and hand back a clone with the
/// decrypted (plaintext) values for the live connection loop. The
/// original <see cref="OpenClawConfig"/> instance is mutated so
/// <c>ConfigStore.Save</c> writes encrypted envelopes back to disk
/// on the next save — callers don't need to do the re-save
/// themselves.
/// </summary>
public static class CredentialMigrator
{
    /// <summary>
    /// Returns a clone of <paramref name="config"/> with
    /// <c>Gateway.Token</c> / <c>Gateway.Password</c> / profile tokens
    /// decrypted for runtime use. The original instance is mutated so
    /// those same fields are re-protected and will be written back
    /// encrypted on the next save. If the fields are already
    /// encrypted, the migrator just decrypts them into the clone.
    /// </summary>
    public static OpenClawConfig Migrate(OpenClawConfig config, ISecretProtector protector)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(protector);

        // Decrypt existing envelopes for runtime consumption.
        var runtime = config.Clone();
        runtime.Gateway.Token = DecryptIfProtected(config.Gateway.Token, protector);
        runtime.Gateway.Password = DecryptIfProtected(config.Gateway.Password, protector);
        foreach (var profile in EnumerateProfiles(runtime))
        {
            profile.Token = DecryptIfProtected(profile.Token, protector);
            profile.Password = DecryptIfProtected(profile.Password, protector);
        }

        // Re-encrypt the persisted instance so the next save hides
        // plaintext credentials.
        ProtectInPlace(config.Gateway, protector);
        foreach (var profile in EnumerateProfiles(config))
        {
            if (!string.IsNullOrEmpty(profile.Token) && !protector.IsProtected(profile.Token))
            {
                profile.Token = protector.Protect(profile.Token!);
            }
            if (!string.IsNullOrEmpty(profile.Password) && !protector.IsProtected(profile.Password))
            {
                profile.Password = protector.Protect(profile.Password!);
            }
        }

        return runtime;
    }

    /// <summary>
    /// Re-encrypt the top-level gateway token/password in-place.
    /// Public so <see cref="ConfigStore"/>-adjacent code can invoke it
    /// directly from a save path without full migration.
    /// </summary>
    public static void ProtectInPlace(GatewayConfig gateway, ISecretProtector protector)
    {
        if (!string.IsNullOrEmpty(gateway.Token) && !protector.IsProtected(gateway.Token))
        {
            gateway.Token = protector.Protect(gateway.Token!);
        }
        if (!string.IsNullOrEmpty(gateway.Password) && !protector.IsProtected(gateway.Password))
        {
            gateway.Password = protector.Protect(gateway.Password!);
        }
    }

    private static string? DecryptIfProtected(string? value, ISecretProtector protector)
    {
        if (string.IsNullOrEmpty(value)) return value;
        if (!protector.IsProtected(value)) return value;
        try
        {
            return protector.Unprotect(value);
        }
        catch (SecretProtectorException)
        {
            // If decryption fails (for example the config was copied
            // from another machine), fall through with the original
            // value so the user sees a TLS/auth failure they can fix
            // from Settings rather than a crash at startup.
            return value;
        }
    }

    private static IEnumerable<GatewayProfile> EnumerateProfiles(OpenClawConfig config)
    {
        var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
        return snapshot.Profiles;
    }
}
