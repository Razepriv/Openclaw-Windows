using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace OpenClaw.Core.Security;

/// <summary>
/// Phase 10: Windows DPAPI-backed <see cref="ISecretProtector"/>. Uses
/// <c>ProtectedData.Protect</c> with <c>DataProtectionScope.CurrentUser</c>
/// so only the Windows user who encrypted the token can decrypt it,
/// and only on the same machine.
///
/// The envelope format is <c>dpapi:v1:&lt;base64 cipher&gt;</c>. The
/// prefix makes it trivial to tell protected values from Phase 1
/// plaintext tokens and enables the migrator to re-encrypt values that
/// are found unprotected on load.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    public const string EnvelopePrefix = "dpapi:v1:";

    /// <summary>
    /// Optional entropy bytes mixed into the DPAPI blob. Using a
    /// non-null entropy ties the ciphertext to an OpenClaw-specific
    /// scope so unrelated tools running as the same user can't
    /// trivially decrypt the stored token.
    /// </summary>
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("openclaw.windows.v1");

    public bool IsProtected(string? payload)
        => !string.IsNullOrEmpty(payload) && payload.StartsWith(EnvelopePrefix, StringComparison.Ordinal);

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        if (plaintext.Length == 0) return plaintext;

        var bytes = Encoding.UTF8.GetBytes(plaintext);
        byte[] encrypted;
        try
        {
            encrypted = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            throw new SecretProtectorException("DPAPI Protect failed", ex);
        }
        return EnvelopePrefix + Convert.ToBase64String(encrypted);
    }

    public string Unprotect(string payload)
    {
        if (string.IsNullOrEmpty(payload)) return payload;
        if (!IsProtected(payload))
        {
            // Back-compat: Phase 1 stored raw plaintext. Return as-is
            // so existing users' tokens keep working while the loader
            // re-protects them on next save.
            return payload;
        }

        var base64 = payload.Substring(EnvelopePrefix.Length);
        byte[] cipher;
        try
        {
            cipher = Convert.FromBase64String(base64);
        }
        catch (FormatException ex)
        {
            throw new SecretProtectorException("DPAPI envelope is not valid base64", ex);
        }

        try
        {
            var plainBytes = ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException ex)
        {
            throw new SecretProtectorException("DPAPI Unprotect failed", ex);
        }
    }
}

/// <summary>
/// Pass-through protector used by unit tests. Wraps values in the
/// same envelope prefix so the migration path can exercise the
/// is-protected branch without a real DPAPI call.
/// </summary>
public sealed class FakeSecretProtector : ISecretProtector
{
    public const string FakeEnvelopePrefix = "fake:v1:";

    public bool IsProtected(string? payload)
        => !string.IsNullOrEmpty(payload) && payload.StartsWith(FakeEnvelopePrefix, StringComparison.Ordinal);

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        if (plaintext.Length == 0) return plaintext;
        return FakeEnvelopePrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext));
    }

    public string Unprotect(string payload)
    {
        if (!IsProtected(payload)) return payload;
        var base64 = payload.Substring(FakeEnvelopePrefix.Length);
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }
}
