using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenClaw.Core.Gateway;

/// <summary>
/// TLS leaf certificate pinning helpers. Fingerprints are SHA-256 hashes of
/// the DER-encoded <see cref="X509Certificate2.RawData"/> (a.k.a. the cert's
/// binary representation), encoded as lowercase hex without separators.
/// </summary>
public static class TlsFingerprint
{
    /// <summary>
    /// Compute the SHA-256 fingerprint of a certificate's DER encoding.
    /// </summary>
    public static string ComputeSha256Hex(X509Certificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var raw = certificate.GetRawCertData();
        return ComputeSha256Hex(raw);
    }

    /// <summary>
    /// Compute the SHA-256 fingerprint of an arbitrary byte buffer.
    /// </summary>
    public static string ComputeSha256Hex(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Returns true if the supplied certificate matches any of the pinned
    /// fingerprints. Comparison is lowercase hex, invariant culture.
    /// </summary>
    public static bool Matches(X509Certificate certificate, IEnumerable<string> pinnedFingerprints)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(pinnedFingerprints);
        var actual = ComputeSha256Hex(certificate);
        foreach (var pin in pinnedFingerprints)
        {
            if (string.IsNullOrWhiteSpace(pin)) continue;
            if (string.Equals(Normalize(pin), actual, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Normalize a user-supplied fingerprint by stripping common separators
    /// (colons, whitespace, dashes) and lowercasing. Does not validate length.
    /// </summary>
    public static string Normalize(string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(fingerprint);
        Span<char> buf = stackalloc char[fingerprint.Length];
        int idx = 0;
        foreach (var c in fingerprint)
        {
            if (c is ':' or '-' or ' ' or '\t' or '\r' or '\n') continue;
            buf[idx++] = char.ToLowerInvariant(c);
        }
        return new string(buf[..idx]);
    }
}
