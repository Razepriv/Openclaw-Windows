using System.Globalization;
using System.Runtime.Versioning;
using System.Windows;
using OpenClaw.Core.Remote;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Modal dialog for adding a Tailscale-backed gateway profile. The
/// caller provides a fresh <see cref="TailscaleStatusSnapshot"/>; the
/// dialog lists every online peer so the user picks one and supplies a
/// name + port.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class RemoteGatewayTailscaleDialog : Window
{
    private readonly TailscaleStatusSnapshot _snapshot;

    public RemoteGatewayTailscaleDialog(TailscaleStatusSnapshot snapshot)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        InitializeComponent();
        foreach (var peer in snapshot.Peers)
        {
            PeersList.Items.Add(new TailscalePeerRow(peer));
        }
    }

    public GatewayProfile? BuildProfile()
    {
        if (PeersList.SelectedItem is not TailscalePeerRow row)
        {
            MessageBox.Show(this, "Select a peer.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        var name = NameTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(name)) name = row.Peer.HostName ?? row.Peer.DnsName ?? "Tailscale gateway";
        if (!int.TryParse(PortTextBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) || port <= 0)
        {
            MessageBox.Show(this, "Port must be a positive integer.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        var host = row.Peer.PrimaryIp ?? row.Peer.DnsName ?? row.Peer.HostName;
        if (string.IsNullOrEmpty(host))
        {
            MessageBox.Show(this, "Selected peer has no reachable host.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return new GatewayProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = GatewayProfileKinds.Tailscale,
            Host = host,
            Port = port,
            Tls = TlsCheckBox.IsChecked == true,
            Tailscale = new TailscalePeerReference
            {
                NodeId = row.Peer.Id,
                HostName = row.Peer.HostName,
                DnsName = row.Peer.DnsName,
                TailnetIp = row.Peer.PrimaryIp,
            },
        };
    }

    private void AddClicked(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void CancelClicked(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}

public sealed class TailscalePeerRow
{
    public TailscalePeerRow(TailscalePeer peer)
    {
        Peer = peer;
    }

    public TailscalePeer Peer { get; }
    public string? HostName => Peer.HostName;
    public string? DnsName => Peer.DnsName;
    public string? PrimaryIp => Peer.PrimaryIp;
    public string Online => Peer.Online ? "yes" : "no";
}
