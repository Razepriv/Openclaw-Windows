using System.Globalization;
using System.Runtime.Versioning;
using System.Windows;
using OpenClaw.Core.Remote;

namespace OpenClaw.Tray.Windows;

[SupportedOSPlatform("windows")]
public partial class RemoteGatewayManualDialog : Window
{
    public RemoteGatewayManualDialog()
    {
        InitializeComponent();
    }

    public GatewayProfile? BuildProfile()
    {
        var name = NameTextBox.Text?.Trim();
        var host = HostTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show(this, "Profile name is required.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (string.IsNullOrEmpty(host))
        {
            MessageBox.Show(this, "Host is required.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        if (!int.TryParse(PortTextBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) || port <= 0)
        {
            MessageBox.Show(this, "Port must be a positive integer.", "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return new GatewayProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = GatewayProfileKinds.Manual,
            Host = host,
            Port = port,
            Tls = TlsCheckBox.IsChecked == true,
            Token = string.IsNullOrEmpty(TokenPasswordBox.Password) ? null : TokenPasswordBox.Password,
        };
    }

    /// <summary>Phase 12 A5: pre-populate from an existing profile for editing.</summary>
    public void PopulateFrom(GatewayProfile profile)
    {
        NameTextBox.Text = profile.Name;
        HostTextBox.Text = profile.Host;
        PortTextBox.Text = profile.Port.ToString(CultureInfo.InvariantCulture);
        TlsCheckBox.IsChecked = profile.Tls;
        // Don't pre-fill the token — it's decrypted for runtime but we
        // don't want to show it in a dialog text field. The user can
        // re-enter it if they need to change it.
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
