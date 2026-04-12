using FluentAssertions;
using OpenClaw.Core.Config;
using OpenClaw.Core.Remote;

namespace OpenClaw.Windows.Tests.Phase7;

public sealed class GatewayProfileSerializationTests
{
    [Fact]
    public void LoadFromConfig_EmptyConfig_SynthesizesLocalProfile()
    {
        var config = new OpenClawConfig();
        config.Gateway.Host = "10.0.0.5";
        config.Gateway.Port = 19000;
        config.Gateway.Tls = true;
        config.Gateway.TlsFingerprints = new List<string> { "abc" };

        var snapshot = GatewayProfileSerialization.LoadFromConfig(config);
        snapshot.Profiles.Should().HaveCount(1);
        snapshot.Profiles[0].Id.Should().Be("local");
        snapshot.Profiles[0].Host.Should().Be("10.0.0.5");
        snapshot.Profiles[0].Port.Should().Be(19000);
        snapshot.Profiles[0].Tls.Should().BeTrue();
        snapshot.Profiles[0].TlsFingerprints.Should().BeEquivalentTo(new[] { "abc" });
        snapshot.ActiveProfileId.Should().Be("local");
    }

    [Fact]
    public void SaveThenLoad_RoundTripsProfiles()
    {
        var config = new OpenClawConfig();
        var snapshot = new GatewayProfileSerialization.Snapshot
        {
            Profiles = new List<GatewayProfile>
            {
                new() { Id = "local", Name = "Local", Kind = GatewayProfileKinds.Local, Host = "127.0.0.1", Port = 18789 },
                new() { Id = "tnet", Name = "VPS", Kind = GatewayProfileKinds.Tailscale, Host = "100.64.0.5", Port = 18789 },
            },
            ActiveProfileId = "tnet",
        };
        GatewayProfileSerialization.SaveIntoConfig(config, snapshot);

        var reloaded = GatewayProfileSerialization.LoadFromConfig(config);
        reloaded.Profiles.Should().HaveCount(2);
        reloaded.Profiles.Select(p => p.Id).Should().BeEquivalentTo(new[] { "local", "tnet" });
        reloaded.ActiveProfileId.Should().Be("tnet");
    }

    [Fact]
    public void Save_MirrorsActiveProfileIntoLegacyGatewaySection()
    {
        var config = new OpenClawConfig();
        var snapshot = new GatewayProfileSerialization.Snapshot
        {
            Profiles = new List<GatewayProfile>
            {
                new() { Id = "prod", Name = "Prod", Kind = GatewayProfileKinds.Manual, Host = "10.1.1.1", Port = 18888, Tls = true, Token = "abc" },
            },
            ActiveProfileId = "prod",
        };
        GatewayProfileSerialization.SaveIntoConfig(config, snapshot);
        config.Gateway.Host.Should().Be("10.1.1.1");
        config.Gateway.Port.Should().Be(18888);
        config.Gateway.Tls.Should().BeTrue();
        config.Gateway.Token.Should().Be("abc");
    }

    [Fact]
    public void FindActive_StaleIdFallsBackToFirstProfile()
    {
        var snapshot = new GatewayProfileSerialization.Snapshot
        {
            Profiles = new List<GatewayProfile>
            {
                new() { Id = "local", Name = "Local", Kind = GatewayProfileKinds.Local, Host = "h", Port = 1 },
                new() { Id = "tnet", Name = "T", Kind = GatewayProfileKinds.Tailscale, Host = "h", Port = 1 },
            },
            ActiveProfileId = "ghost",
        };
        snapshot.FindActive().Id.Should().Be("local");
    }

    [Fact]
    public void MaterializeLocalFromGateway_CopiesFields()
    {
        var gateway = new GatewayConfig
        {
            Host = "127.0.0.1",
            Port = 1234,
            Tls = false,
            Token = "t",
            TlsFingerprints = new List<string> { "x" },
        };
        var profile = GatewayProfileSerialization.MaterializeLocalFromGateway(gateway);
        profile.Id.Should().Be("local");
        profile.Kind.Should().Be(GatewayProfileKinds.Local);
        profile.Host.Should().Be("127.0.0.1");
        profile.Port.Should().Be(1234);
        profile.Token.Should().Be("t");
        profile.TlsFingerprints.Should().BeEquivalentTo(new[] { "x" });
    }
}

public sealed class GatewayProfileStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _tempPath;
    private readonly ConfigStore _configStore;

    public GatewayProfileStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "openclaw-profiles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _tempPath = Path.Combine(_tempDir, "openclaw.json");
        _configStore = new ConfigStore(_tempPath);
    }

    [Fact]
    public void List_OnFirstAccess_ReturnsSynthesizedLocalProfile()
    {
        var store = new GatewayProfileStore(_configStore);
        var profiles = store.List();
        profiles.Should().HaveCount(1);
        profiles[0].Id.Should().Be("local");
    }

    [Fact]
    public void Add_GeneratesIdWhenBlank()
    {
        var store = new GatewayProfileStore(_configStore);
        var added = store.Add(new GatewayProfile { Id = "", Name = "New", Kind = GatewayProfileKinds.Manual });
        added.Id.Should().NotBeNullOrEmpty();
        store.List().Should().ContainSingle(p => p.Id == added.Id);
    }

    [Fact]
    public void Add_PersistsThroughReload()
    {
        var store = new GatewayProfileStore(_configStore);
        store.Add(new GatewayProfile { Id = "vps", Name = "VPS", Kind = GatewayProfileKinds.Manual, Host = "5.6.7.8", Port = 18789 });

        // New store instance sharing the same config file should see the profile.
        var second = new GatewayProfileStore(_configStore);
        second.List().Should().Contain(p => p.Id == "vps");
    }

    [Fact]
    public void SetActive_UpdatesActive()
    {
        var store = new GatewayProfileStore(_configStore);
        store.Add(new GatewayProfile { Id = "vps", Name = "VPS", Kind = GatewayProfileKinds.Manual });
        store.SetActive("vps").Should().BeTrue();
        store.GetActive().Id.Should().Be("vps");
    }

    [Fact]
    public void SetActive_UnknownId_ReturnsFalse()
    {
        var store = new GatewayProfileStore(_configStore);
        store.SetActive("ghost").Should().BeFalse();
    }

    [Fact]
    public void Remove_RemovesProfileAndReassignsActive()
    {
        var store = new GatewayProfileStore(_configStore);
        store.Add(new GatewayProfile { Id = "vps", Name = "VPS", Kind = GatewayProfileKinds.Manual });
        store.SetActive("vps");
        store.Remove("vps").Should().BeTrue();
        store.List().Should().NotContain(p => p.Id == "vps");
        // Active falls back to the remaining "local" profile.
        store.GetActive().Id.Should().Be("local");
    }

    [Fact]
    public void Update_ReplacesExistingProfileFields()
    {
        var store = new GatewayProfileStore(_configStore);
        store.Add(new GatewayProfile { Id = "vps", Name = "VPS", Kind = GatewayProfileKinds.Manual, Port = 1 });
        var modified = new GatewayProfile { Id = "vps", Name = "VPS (prod)", Kind = GatewayProfileKinds.Manual, Port = 9000 };
        store.Update(modified).Should().BeTrue();
        var reloaded = store.List().Single(p => p.Id == "vps");
        reloaded.Name.Should().Be("VPS (prod)");
        reloaded.Port.Should().Be(9000);
    }

    [Fact]
    public void Update_UnknownId_ReturnsFalse()
    {
        var store = new GatewayProfileStore(_configStore);
        store.Update(new GatewayProfile { Id = "ghost", Name = "x", Kind = GatewayProfileKinds.Manual }).Should().BeFalse();
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
