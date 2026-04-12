using FluentAssertions;
using OpenClaw.Core.Config;
using OpenClaw.Core.Security;

namespace OpenClaw.Windows.Tests.Phase10;

public sealed class CredentialMigratorTests
{
    [Fact]
    public void Migrate_Null_Throws()
    {
        var protector = new FakeSecretProtector();
        var act1 = () => CredentialMigrator.Migrate(null!, protector);
        act1.Should().Throw<ArgumentNullException>();

        var act2 = () => CredentialMigrator.Migrate(new OpenClawConfig(), null!);
        act2.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Migrate_PlaintextGatewayToken_ReturnsPlaintextCloneAndProtectsOriginal()
    {
        var protector = new FakeSecretProtector();
        var config = new OpenClawConfig();
        config.Gateway.Token = "plain";
        config.Gateway.Password = "pw";

        var runtime = CredentialMigrator.Migrate(config, protector);
        runtime.Gateway.Token.Should().Be("plain");
        runtime.Gateway.Password.Should().Be("pw");
        // Original is now wrapped.
        protector.IsProtected(config.Gateway.Token).Should().BeTrue();
        protector.IsProtected(config.Gateway.Password).Should().BeTrue();
    }

    [Fact]
    public void Migrate_AlreadyProtected_DecryptsForRuntimeAndLeavesOriginal()
    {
        var protector = new FakeSecretProtector();
        var config = new OpenClawConfig();
        config.Gateway.Token = protector.Protect("already-encrypted");

        var runtime = CredentialMigrator.Migrate(config, protector);
        runtime.Gateway.Token.Should().Be("already-encrypted");
        // Original stays protected (not double-wrapped).
        config.Gateway.Token.Should().StartWith("fake:v1:");
        config.Gateway.Token.Should().NotStartWith("fake:v1:fake:v1:");
    }

    [Fact]
    public void Migrate_EmptyToken_Noop()
    {
        var protector = new FakeSecretProtector();
        var config = new OpenClawConfig();
        config.Gateway.Token = null;
        config.Gateway.Password = "";

        var runtime = CredentialMigrator.Migrate(config, protector);
        runtime.Gateway.Token.Should().BeNull();
        runtime.Gateway.Password.Should().Be("");
    }

    [Fact]
    public void ProtectInPlace_WrapsBothFields()
    {
        var protector = new FakeSecretProtector();
        var gw = new GatewayConfig { Token = "t", Password = "p" };
        CredentialMigrator.ProtectInPlace(gw, protector);
        protector.IsProtected(gw.Token).Should().BeTrue();
        protector.IsProtected(gw.Password).Should().BeTrue();
    }

    [Fact]
    public void ProtectInPlace_SkipsAlreadyProtected()
    {
        var protector = new FakeSecretProtector();
        var original = protector.Protect("x");
        var gw = new GatewayConfig { Token = original };
        CredentialMigrator.ProtectInPlace(gw, protector);
        gw.Token.Should().Be(original); // unchanged — not double-wrapped
    }
}
