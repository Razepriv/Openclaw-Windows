using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using System.Windows;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Remote;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Phase 7 UI for managing remote gateway profiles. Calls into
/// <see cref="IGatewayProfileStore"/> for persistence,
/// <see cref="ITailscaleClient"/> for the Tailscale-add flow, and
/// <see cref="ISshTunnelManager"/> for starting/stopping SSH tunnels.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class RemoteGatewaysWindow : Window
{
    private readonly IGatewayProfileStore _profileStore;
    private readonly ITailscaleClient _tailscale;
    private readonly ISshTunnelManager _sshTunnel;
    private readonly ILogger<RemoteGatewaysWindow> _logger;

    public ObservableCollection<ProfileRow> Rows { get; } = new();

    public RemoteGatewaysWindow(
        IGatewayProfileStore profileStore,
        ITailscaleClient tailscale,
        ISshTunnelManager sshTunnel,
        ILogger<RemoteGatewaysWindow> logger)
    {
        _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
        _tailscale = tailscale ?? throw new ArgumentNullException(nameof(tailscale));
        _sshTunnel = sshTunnel ?? throw new ArgumentNullException(nameof(sshTunnel));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeComponent();
        ProfilesList.ItemsSource = Rows;
        Loaded += (_, _) => Refresh();
        Closing += OnClosing;
    }

    public void Refresh()
    {
        try
        {
            var profiles = _profileStore.List();
            var active = _profileStore.GetActive();
            Rows.Clear();
            foreach (var profile in profiles)
            {
                Rows.Add(new ProfileRow(profile, isActive: profile.Id == active.Id));
            }
            StatusText.Text = $"{Rows.Count} profile(s). Active: {active.Name}.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh remote gateways");
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private void RefreshClicked(object sender, RoutedEventArgs e) => Refresh();

    private void ActivateClicked(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not ProfileRow row) return;
        if (_profileStore.SetActive(row.Id))
        {
            StatusText.Text = $"Activated '{row.Name}'. Reconnect the tray to apply.";
            Refresh();
        }
        else
        {
            StatusText.Text = "Failed to activate profile.";
        }
    }

    private void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not ProfileRow row) return;
        if (row.IsActive)
        {
            MessageBox.Show(this, "Cannot remove the active profile. Activate another first.",
                "OpenClaw", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var confirm = MessageBox.Show(
            this, $"Remove profile '{row.Name}'?", "OpenClaw",
            MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK) return;
        if (_profileStore.Remove(row.Id))
        {
            Refresh();
        }
    }

    private async void AddTailscaleClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            StatusText.Text = "Querying tailscale status…";
            var snapshot = await _tailscale.GetStatusAsync().ConfigureAwait(true);
            if (!snapshot.Ok)
            {
                StatusText.Text = $"Tailscale: {snapshot.ErrorMessage}";
                return;
            }
            if (snapshot.Peers.Count == 0)
            {
                StatusText.Text = "Tailscale status returned no peers. Nothing to add.";
                return;
            }
            var dialog = new RemoteGatewayTailscaleDialog(snapshot) { Owner = this };
            if (dialog.ShowDialog() != true) return;
            var profile = dialog.BuildProfile();
            if (profile is null) return;
            _profileStore.Add(profile);
            StatusText.Text = $"Added Tailscale profile '{profile.Name}'.";
            Refresh();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Add Tailscale flow failed");
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private void AddSshClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new RemoteGatewaySshDialog { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var profile = dialog.BuildProfile();
        if (profile is null) return;
        _profileStore.Add(profile);
        StatusText.Text = $"Added SSH tunnel profile '{profile.Name}'.";
        Refresh();
    }

    private void AddManualClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new RemoteGatewayManualDialog { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var profile = dialog.BuildProfile();
        if (profile is null) return;
        _profileStore.Add(profile);
        StatusText.Text = $"Added manual profile '{profile.Name}'.";
        Refresh();
    }

    private void EditClicked(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not ProfileRow row) return;
        var dialog = new RemoteGatewayManualDialog { Owner = this };
        dialog.Title = "Edit Gateway Profile";
        dialog.PopulateFrom(row.Profile);
        if (dialog.ShowDialog() != true) return;
        var updated = dialog.BuildProfile();
        if (updated is null) return;
        // Preserve the original id so the profile store's Update path
        // replaces in-place rather than creating a duplicate.
        updated.Id = row.Id;
        updated.Kind = row.Profile.Kind;
        updated.SshTunnel = row.Profile.SshTunnel;
        updated.Tailscale = row.Profile.Tailscale;
        if (_profileStore.Update(updated))
        {
            StatusText.Text = $"Updated '{updated.Name}'.";
            Refresh();
        }
        else
        {
            StatusText.Text = "Failed to update profile.";
        }
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Hide();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}

/// <summary>View-model row for the profile list.</summary>
public sealed class ProfileRow
{
    public ProfileRow(GatewayProfile profile, bool isActive)
    {
        Profile = profile;
        IsActive = isActive;
    }

    public GatewayProfile Profile { get; }
    public bool IsActive { get; }
    public string Id => Profile.Id;
    public string Name => Profile.Name;
    public string ActiveMarker => IsActive ? "✔" : string.Empty;
    public string KindDisplay => Profile.Kind switch
    {
        GatewayProfileKinds.Local => "Local",
        GatewayProfileKinds.Tailscale => "Tailscale",
        GatewayProfileKinds.SshTunnel => "SSH tunnel",
        _ => "Manual",
    };
    public string Endpoint => $"{(Profile.Tls ? "wss" : "ws")}://{Profile.Host}:{Profile.Port}/";
    public string Notes => Profile.Kind switch
    {
        GatewayProfileKinds.Tailscale => Profile.Tailscale?.DnsName ?? Profile.Tailscale?.HostName ?? string.Empty,
        GatewayProfileKinds.SshTunnel => Profile.SshTunnel is { SshHost: var h } ? h : string.Empty,
        _ => Profile.TlsFingerprints.Count > 0 ? $"{Profile.TlsFingerprints.Count} pinned fp" : string.Empty,
    };
}
