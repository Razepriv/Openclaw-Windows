using FluentAssertions;
using OpenClaw.Core.Config;
using OpenClaw.Core.Security;

namespace OpenClaw.Windows.Tests.Phase10;

public sealed class FakeSecretProtectorTests
{
    [Fact]
    public void RoundTrip_PreservesPlaintext()
    {
        var protector = new FakeSecretProtector();
        var encrypted = protector.Protect("supersecret");
        encrypted.Should().StartWith("fake:v1:");
        protector.IsProtected(encrypted).Should().BeTrue();
        protector.Unprotect(encrypted).Should().Be("supersecret");
    }

    [Fact]
    public void Unprotect_PlainText_PassesThrough()
    {
        var protector = new FakeSecretProtector();
        protector.Unprotect("not-an-envelope").Should().Be("not-an-envelope");
        protector.IsProtected("not-an-envelope").Should().BeFalse();
    }

    [Fact]
    public void Protect_EmptyString_ReturnsEmpty()
    {
        var protector = new FakeSecretProtector();
        protector.Protect(string.Empty).Should().Be(string.Empty);
    }

    [Fact]
    public void Protect_NullThrows()
    {
        var protector = new FakeSecretProtector();
        var act = () => protector.Protect(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void IsProtected_NullOrEmpty_False()
    {
        var protector = new FakeSecretProtector();
        protector.IsProtected(null).Should().BeFalse();
        protector.IsProtected(string.Empty).Should().BeFalse();
    }
}

public sealed class DpapiSecretProtectorTests
{
    // DpapiSecretProtector uses real Windows DPAPI — runs fine in
    // xUnit under the current user on Windows CI. The protected value
    // is only decryptable by the same user on the same machine, which
    // is exactly what we want to verify.

    [Fact]
    public void RoundTrip_PreservesPlaintext()
    {
        var protector = new DpapiSecretProtector();
        var encrypted = protector.Protect("hello-token");
        encrypted.Should().StartWith(DpapiSecretProtector.EnvelopePrefix);
        protector.IsProtected(encrypted).Should().BeTrue();
        protector.Unprotect(encrypted).Should().Be("hello-token");
    }

    [Fact]
    public void Unprotect_Plaintext_PassesThrough()
    {
        var protector = new DpapiSecretProtector();
        protector.Unprotect("raw-phase-1-token").Should().Be("raw-phase-1-token");
    }

    [Fact]
    public void Unprotect_BadEnvelope_Throws()
    {
        var protector = new DpapiSecretProtector();
        var act = () => protector.Unprotect(DpapiSecretProtector.EnvelopePrefix + "!!!not-base64!!!");
        act.Should().Throw<SecretProtectorException>();
    }

    [Fact]
    public void Unprotect_ValidBase64_InvalidCipher_Throws()
    {
        var protector = new DpapiSecretProtector();
        var bogus = DpapiSecretProtector.EnvelopePrefix + Convert.ToBase64String(new byte[] { 1, 2, 3, 4 });
        var act = () => protector.Unprotect(bogus);
        act.Should().Throw<SecretProtectorException>();
    }

    [Fact]
    public void Protect_TwoCalls_ProduceDifferentCiphertext()
    {
        // DPAPI adds per-call entropy internally, so the same plaintext
        // should encrypt to a different envelope every time — a smoke
        // test that we're actually invoking the real API.
        var protector = new DpapiSecretProtector();
        var a = protector.Protect("token");
        var b = protector.Protect("token");
        a.Should().NotBe(b);
        protector.Unprotect(a).Should().Be("token");
        protector.Unprotect(b).Should().Be("token");
    }

    [Fact]
    public void IsProtected_RecognizesEnvelope()
    {
        var protector = new DpapiSecretProtector();
        protector.IsProtected(null).Should().BeFalse();
        protector.IsProtected("").Should().BeFalse();
        protector.IsProtected("raw").Should().BeFalse();
        protector.IsProtected(DpapiSecretProtector.EnvelopePrefix + "xxx").Should().BeTrue();
    }
}

public sealed class ConfigStoreWithProtectorTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _tempPath;

    public ConfigStoreWithProtectorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _tempPath = Path.Combine(_tempDir, "openclaw.json");
    }

    [Fact]
    public void Save_WritesEnvelopedTokenToDisk()
    {
        var protector = new FakeSecretProtector();
        var store = new ConfigStore(_tempPath, protector: protector);
        var config = new OpenClawConfig();
        config.Gateway.Token = "plaintext-token";
        store.Save(config);

        var json = File.ReadAllText(_tempPath);
        json.Should().NotContain("plaintext-token");
        json.Should().Contain("fake:v1:");
    }

    [Fact]
    public void Load_DecryptsEnvelopedToken()
    {
        var protector = new FakeSecretProtector();
        var saver = new ConfigStore(_tempPath, protector: protector);
        var config = new OpenClawConfig();
        config.Gateway.Token = "the-secret";
        saver.Save(config);

        var loader = new ConfigStore(_tempPath, protector: protector);
        var loaded = loader.Load();
        loaded.Gateway.Token.Should().Be("the-secret");
    }

    [Fact]
    public void Save_IsIdempotent_AlreadyProtectedTokenStaysProtectedOnce()
    {
        var protector = new FakeSecretProtector();
        var store = new ConfigStore(_tempPath, protector: protector);
        var config = new OpenClawConfig();
        config.Gateway.Token = "once";
        store.Save(config);
        var firstOnDisk = File.ReadAllText(_tempPath);

        // Second save should not double-wrap — the load decrypts,
        // then save re-protects from plaintext, so the envelope
        // content may differ (fresh protection) but it's still a
        // single envelope.
        var loaded = store.Load();
        store.Save(loaded);
        var secondOnDisk = File.ReadAllText(_tempPath);
        secondOnDisk.Should().Contain("fake:v1:");
        secondOnDisk.Should().NotContain("fake:v1:fake:v1:");
    }

    [Fact]
    public void Load_PlaintextPhase1Token_PassesThroughUnchanged()
    {
        // Simulate a Phase 1 config written with a raw token. Load
        // should return the plaintext value so the user's Phase 1
        // install keeps working, then save re-protects.
        File.WriteAllText(_tempPath, """{"gateway":{"host":"h","port":1,"token":"legacy-raw-token"}}""");
        var protector = new FakeSecretProtector();
        var store = new ConfigStore(_tempPath, protector: protector);
        var loaded = store.Load();
        loaded.Gateway.Token.Should().Be("legacy-raw-token");

        store.Save(loaded);
        var json = File.ReadAllText(_tempPath);
        json.Should().NotContain("legacy-raw-token");
        json.Should().Contain("fake:v1:");
    }

    [Fact]
    public void Load_NoProtector_ReturnsRawValue()
    {
        // Without a protector the store behaves exactly as Phase 1.
        File.WriteAllText(_tempPath, """{"gateway":{"host":"h","port":1,"token":"raw"}}""");
        var store = new ConfigStore(_tempPath);
        var loaded = store.Load();
        loaded.Gateway.Token.Should().Be("raw");
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
