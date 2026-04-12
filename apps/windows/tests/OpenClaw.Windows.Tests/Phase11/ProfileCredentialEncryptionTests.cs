using FluentAssertions;
using OpenClaw.Core.Config;
using OpenClaw.Core.Remote;
using OpenClaw.Core.Security;

namespace OpenClaw.Windows.Tests.Phase11;

/// <summary>
/// Post-Phase-11 audit fix: profile-level credentials persisted via the
/// Phase 7 <see cref="GatewayProfileStore"/> were originally bypassed
/// by the Phase 10 encryption path because they live inside
/// <see cref="OpenClawConfig.AdditionalProperties"/> rather than the
/// top-level <c>gateway</c> section. These tests cover the fix: round
/// tripping a profile with a token through <see cref="ConfigStore"/>
/// + <see cref="ISecretProtector"/> now encrypts on save and decrypts
/// on load.
/// </summary>
public sealed class ProfileCredentialEncryptionTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _tempPath;

    public ProfileCredentialEncryptionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-profile-enc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _tempPath = Path.Combine(_tempDir, "openclaw.json");
    }

    [Fact]
    public void Save_ProfileToken_IsEncryptedOnDisk()
    {
        var protector = new FakeSecretProtector();
        var store = new ConfigStore(_tempPath, protector: protector);
        var profileStore = new GatewayProfileStore(store);
        profileStore.Add(new GatewayProfile
        {
            Id = "vps",
            Name = "VPS",
            Kind = GatewayProfileKinds.Manual,
            Host = "10.0.0.5",
            Port = 18789,
            Token = "profile-secret-token",
        });

        var onDisk = File.ReadAllText(_tempPath);
        onDisk.Should().NotContain("profile-secret-token");
        onDisk.Should().Contain("fake:v1:");
    }

    [Fact]
    public void Load_ProfileToken_IsDecryptedForRuntime()
    {
        var protector = new FakeSecretProtector();
        var saver = new ConfigStore(_tempPath, protector: protector);
        var profileStore = new GatewayProfileStore(saver);
        profileStore.Add(new GatewayProfile
        {
            Id = "vps",
            Name = "VPS",
            Kind = GatewayProfileKinds.Manual,
            Host = "10.0.0.5",
            Port = 18789,
            Token = "round-trip-token",
        });

        var loader = new ConfigStore(_tempPath, protector: protector);
        var reloaded = loader.Load();
        var snapshot = GatewayProfileSerialization.LoadFromConfig(reloaded);
        var profile = snapshot.Profiles.Single(p => p.Id == "vps");
        profile.Token.Should().Be("round-trip-token");
    }

    [Fact]
    public void Save_MultipleProfiles_AllTokensEncrypted()
    {
        var protector = new FakeSecretProtector();
        var store = new ConfigStore(_tempPath, protector: protector);
        var profileStore = new GatewayProfileStore(store);
        profileStore.Add(new GatewayProfile
        {
            Id = "a",
            Name = "A",
            Kind = GatewayProfileKinds.Manual,
            Token = "secret-A",
        });
        profileStore.Add(new GatewayProfile
        {
            Id = "b",
            Name = "B",
            Kind = GatewayProfileKinds.Manual,
            Token = "secret-B",
            Password = "pw-B",
        });

        var onDisk = File.ReadAllText(_tempPath);
        onDisk.Should().NotContain("secret-A");
        onDisk.Should().NotContain("secret-B");
        onDisk.Should().NotContain("pw-B");
    }

    [Fact]
    public void Save_Idempotent_AlreadyProtectedTokenStaysSingleWrapped()
    {
        var protector = new FakeSecretProtector();
        var store = new ConfigStore(_tempPath, protector: protector);
        var profileStore = new GatewayProfileStore(store);
        profileStore.Add(new GatewayProfile
        {
            Id = "vps",
            Name = "VPS",
            Kind = GatewayProfileKinds.Manual,
            Token = "once",
        });

        // Trigger another save by activating the profile. The saved
        // payload should still have a single envelope — not
        // fake:v1:fake:v1:...
        profileStore.SetActive("vps");
        var onDisk = File.ReadAllText(_tempPath);
        onDisk.Should().Contain("fake:v1:");
        onDisk.Should().NotContain("fake:v1:fake:v1:");
    }

    [Fact]
    public void Load_Phase1PlaintextProfileToken_PassesThroughAndReprotects()
    {
        // Simulate a config written by a pre-fix build: the profile
        // list lives in AdditionalProperties, the token is raw
        // plaintext. The fixed loader should return the plaintext for
        // runtime use and the next save should encrypt it.
        File.WriteAllText(_tempPath, """
{
  "gateway": { "host": "127.0.0.1", "port": 18789 },
  "profiles": [
    {
      "id": "vps",
      "name": "VPS",
      "kind": "manual",
      "host": "10.0.0.5",
      "port": 18789,
      "token": "plaintext-from-phase-1",
      "tlsFingerprints": []
    }
  ],
  "activeProfileId": "vps"
}
""");
        var protector = new FakeSecretProtector();
        var store = new ConfigStore(_tempPath, protector: protector);
        var loaded = store.Load();
        var snapshot = GatewayProfileSerialization.LoadFromConfig(loaded);
        var profile = snapshot.Profiles.Single(p => p.Id == "vps");
        profile.Token.Should().Be("plaintext-from-phase-1");

        // Re-save and verify the plaintext is gone.
        store.Save(loaded);
        var onDisk = File.ReadAllText(_tempPath);
        onDisk.Should().NotContain("plaintext-from-phase-1");
        onDisk.Should().Contain("fake:v1:");
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
