using FluentAssertions;
using OpenClaw.Core.Remote;

namespace OpenClaw.Windows.Tests.Phase7;

public sealed class GatewayProfileKindsTests
{
    [Fact]
    public void All_HasFourKnownKinds()
    {
        GatewayProfileKinds.All.Should().HaveCount(4);
        GatewayProfileKinds.All.Should().Contain(new[]
        {
            GatewayProfileKinds.Local,
            GatewayProfileKinds.Manual,
            GatewayProfileKinds.Tailscale,
            GatewayProfileKinds.SshTunnel,
        });
    }

    [Theory]
    [InlineData("local", true)]
    [InlineData("tailscale", true)]
    [InlineData("ssh-tunnel", true)]
    [InlineData("manual", true)]
    [InlineData("nonsense", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsKnown_RecognizesCanonicalStrings(string? kind, bool expected)
    {
        GatewayProfileKinds.IsKnown(kind).Should().Be(expected);
    }
}

public sealed class GatewayProfileCloneTests
{
    [Fact]
    public void Clone_CopiesAllFields()
    {
        var original = new GatewayProfile
        {
            Id = "abc",
            Name = "Prod",
            Kind = GatewayProfileKinds.SshTunnel,
            Host = "127.0.0.1",
            Port = 18789,
            Tls = true,
            Token = "t",
            Password = "p",
            TlsFingerprints = new List<string> { "aa", "bb" },
            SshTunnel = new SshTunnelOptions
            {
                SshHost = "ubuntu@vps.example.com",
                SshPort = 2222,
                LocalPort = 18800,
                RemoteHost = "127.0.0.1",
                RemotePort = 18789,
                IdentityFile = @"C:\keys\id_rsa",
            },
            Tailscale = new TailscalePeerReference
            {
                NodeId = "node-1",
                HostName = "box",
                DnsName = "box.tailnet.ts.net",
                TailnetIp = "100.64.0.5",
                ExposesGateway = true,
            },
        };

        var copy = original.Clone();
        copy.Should().NotBeSameAs(original);
        copy.Id.Should().Be("abc");
        copy.Name.Should().Be("Prod");
        copy.Kind.Should().Be(GatewayProfileKinds.SshTunnel);
        copy.TlsFingerprints.Should().BeEquivalentTo(new[] { "aa", "bb" });
        copy.TlsFingerprints.Should().NotBeSameAs(original.TlsFingerprints);
        copy.SshTunnel.Should().NotBeNull();
        copy.SshTunnel!.SshHost.Should().Be("ubuntu@vps.example.com");
        copy.SshTunnel.Should().NotBeSameAs(original.SshTunnel);
        copy.Tailscale.Should().NotBeNull();
        copy.Tailscale!.NodeId.Should().Be("node-1");
        copy.Tailscale.Should().NotBeSameAs(original.Tailscale);
    }
}

public sealed class SshTunnelOptionsTests
{
    [Fact]
    public void BuildArguments_MinimalSet()
    {
        var opts = new SshTunnelOptions { SshHost = "user@host" };
        var args = opts.BuildArguments();
        args.Should().Contain("-N");
        args.Should().Contain("-L");
        args.Should().Contain("18789:127.0.0.1:18789");
        args.Should().Contain("user@host");
        args.Should().Contain("-p");
        args.Should().Contain("22");
    }

    [Fact]
    public void BuildArguments_IncludesIdentityFileWhenPresent()
    {
        var opts = new SshTunnelOptions
        {
            SshHost = "user@host",
            IdentityFile = @"C:\keys\id_rsa",
        };
        var args = opts.BuildArguments();
        args.Should().Contain("-i");
        args.Should().Contain(@"C:\keys\id_rsa");
    }

    [Fact]
    public void BuildArguments_OmitsIdentityFileWhenNull()
    {
        var opts = new SshTunnelOptions { SshHost = "user@host", IdentityFile = null };
        var args = opts.BuildArguments();
        args.Should().NotContain("-i");
    }

    [Fact]
    public void BuildArguments_CustomPortsAndRemote()
    {
        var opts = new SshTunnelOptions
        {
            SshHost = "u@h",
            SshPort = 2222,
            LocalPort = 19000,
            RemoteHost = "10.0.0.1",
            RemotePort = 18789,
        };
        var args = opts.BuildArguments();
        args.Should().Contain("19000:10.0.0.1:18789");
        args.Should().Contain("2222");
    }

    [Fact]
    public void BuildArguments_ExtraArgsSplitOnWhitespace()
    {
        var opts = new SshTunnelOptions
        {
            SshHost = "u@h",
            ExtraArgs = "-o StrictHostKeyChecking=no",
        };
        var args = opts.BuildArguments().ToList();
        args.Should().Contain("-o");
        args.Should().Contain("StrictHostKeyChecking=no");
    }

    [Fact]
    public void Clone_IsIndependent()
    {
        var opts = new SshTunnelOptions { SshHost = "u@h", IdentityFile = "/k" };
        var copy = opts.Clone();
        copy.Should().NotBeSameAs(opts);
        copy.SshHost.Should().Be("u@h");
        copy.IdentityFile.Should().Be("/k");
    }
}

public sealed class TailscalePeerReferenceTests
{
    [Fact]
    public void Clone_CopiesAllFields()
    {
        var original = new TailscalePeerReference
        {
            NodeId = "n",
            HostName = "h",
            DnsName = "h.ts.net",
            TailnetIp = "100.64.0.1",
            ExposesGateway = true,
        };
        var copy = original.Clone();
        copy.Should().NotBeSameAs(original);
        copy.NodeId.Should().Be("n");
        copy.HostName.Should().Be("h");
        copy.DnsName.Should().Be("h.ts.net");
        copy.TailnetIp.Should().Be("100.64.0.1");
        copy.ExposesGateway.Should().BeTrue();
    }
}
