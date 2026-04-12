using System.Globalization;
using System.Runtime.Versioning;
using System.Windows;
using OpenClaw.Core.Remote;

namespace OpenClaw.Tray.Windows;

[SupportedOSPlatform("windows")]
public partial class RemoteGatewaySshDialog : Window
{
    public RemoteGatewaySshDialog()
    {
        InitializeComponent();
    }

    public GatewayProfile? BuildProfile()
    {
        var name = NameTextBox.Text?.Trim();
        var sshHost = SshHostTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show(this, "Profile name is required.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (string.IsNullOrEmpty(sshHost))
        {
            MessageBox.Show(this, "SSH target is required.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (!TryParsePort(SshPortTextBox.Text, out var sshPort) || sshPort <= 0)
        {
            MessageBox.Show(this, "SSH port must be a positive integer.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (!TryParsePort(LocalPortTextBox.Text, out var localPort) || localPort <= 0)
        {
            MessageBox.Show(this, "Local port must be a positive integer.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (!TryParsePort(RemotePortTextBox.Text, out var remotePort) || remotePort <= 0)
        {
            MessageBox.Show(this, "Remote port must be a positive integer.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        var remoteHost = RemoteHostTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(remoteHost)) remoteHost = "127.0.0.1";

        return new GatewayProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = GatewayProfileKinds.SshTunnel,
            // The tray dials 127.0.0.1:LocalPort once the tunnel is up.
            Host = "127.0.0.1",
            Port = localPort,
            Tls = TlsCheckBox.IsChecked == true,
            SshTunnel = new SshTunnelOptions
            {
                SshHost = sshHost,
                SshPort = sshPort,
                LocalPort = localPort,
                RemoteHost = remoteHost,
                RemotePort = remotePort,
                IdentityFile = string.IsNullOrWhiteSpace(IdentityFileTextBox.Text) ? null : IdentityFileTextBox.Text.Trim(),
            },
        };
    }

    private static bool TryParsePort(string? text, out int port)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out port);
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
