using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using System.Windows;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Modal dialog shown the first time the Windows app encounters a
/// self-signed or otherwise untrusted gateway certificate. The user
/// verifies the fingerprint out-of-band (against the gateway operator's
/// <c>openclaw doctor</c> output) and approves or rejects the connection.
/// Approved fingerprints are persisted into <c>Gateway.TlsFingerprints</c>
/// so subsequent connects succeed silently.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class TlsTrustPromptDialog : Window
{
    public bool Approved { get; private set; }
    public bool RememberChoice => RememberCheckBox.IsChecked == true;
    public string Fingerprint { get; }

    public TlsTrustPromptDialog(string endpoint, X509Certificate2 certificate, string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(fingerprint);

        Fingerprint = fingerprint;
        InitializeComponent();
        EndpointText.Text = endpoint;
        SubjectText.Text = certificate.Subject;
        IssuerText.Text = certificate.Issuer;
        FingerprintText.Text = fingerprint;
    }

    private void ApproveClicked(object sender, RoutedEventArgs e)
    {
        Approved = true;
        DialogResult = true;
        Close();
    }

    private void RejectClicked(object sender, RoutedEventArgs e)
    {
        Approved = false;
        DialogResult = false;
        Close();
    }
}
