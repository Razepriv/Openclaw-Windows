namespace OpenClaw.Core.Security;

/// <summary>
/// Phase 10 abstraction over a per-user secret protector. The default
/// Windows implementation uses <c>ProtectedData.Protect</c> (DPAPI) so
/// encrypted blobs can only be decrypted by the same Windows user on
/// the same machine. Unit tests inject a plain-pass-through fake so
/// round-trip tests don't need real DPAPI.
/// </summary>
public interface ISecretProtector
{
    /// <summary>
    /// Encrypts a plain-text secret for storage in the config file.
    /// Returns a base64-encoded string with a fixed envelope prefix so
    /// the Phase 10 loader can tell protected values from plaintext
    /// legacy values.
    /// </summary>
    string Protect(string plaintext);

    /// <summary>
    /// Decrypts an envelope produced by <see cref="Protect"/>. Returns
    /// the input unchanged if it is not an envelope (back-compat with
    /// Phase 1 plaintext tokens). Throws
    /// <see cref="SecretProtectorException"/> if an envelope is present
    /// but decryption fails.
    /// </summary>
    string Unprotect(string payload);

    /// <summary>True if <paramref name="payload"/> is a wrapped envelope.</summary>
    bool IsProtected(string? payload);
}

/// <summary>Thrown when an envelope is present but decryption fails.</summary>
public sealed class SecretProtectorException : Exception
{
    public SecretProtectorException(string message) : base(message) { }
    public SecretProtectorException(string message, Exception inner) : base(message, inner) { }
}
