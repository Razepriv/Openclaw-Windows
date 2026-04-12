using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using System.Windows;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// UI for managing device pairing — view pending requests, approve/reject,
/// view currently paired devices, remove stale pairings. Delegates every
/// gateway call to <see cref="IPairingClient"/> so the window itself has no
/// direct dependency on <see cref="GatewayClient"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class PairingWindow : Window
{
    private readonly IPairingClient _pairing;
    private readonly ILogger<PairingWindow> _logger;
    public ObservableCollection<PendingPairingRequest> Pending { get; } = new();
    public ObservableCollection<PairedDevice> Paired { get; } = new();

    public PairingWindow(IPairingClient pairing, ILogger<PairingWindow> logger)
    {
        _pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeComponent();
        PendingList.ItemsSource = Pending;
        PairedList.ItemsSource = Paired;
        Loaded += async (_, _) => await RefreshAsync().ConfigureAwait(true);
        Closing += OnClosing;
    }

    public async Task RefreshAsync()
    {
        try
        {
            var result = await _pairing.ListAsync().ConfigureAwait(true);
            if (!result.Ok)
            {
                ShowError($"device.pair.list failed: {result.ErrorMessage}");
                return;
            }
            Pending.Clear();
            foreach (var entry in result.Pending) Pending.Add(entry);
            Paired.Clear();
            foreach (var entry in result.Paired) Paired.Add(entry);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh pairing list");
            ShowError(ex.Message);
        }
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e)
        => await RefreshAsync().ConfigureAwait(true);

    private async void ApproveClicked(object sender, RoutedEventArgs e)
    {
        if (PendingList.SelectedItem is not PendingPairingRequest selected) return;
        try
        {
            var result = await _pairing.ApproveAsync(selected.RequestId).ConfigureAwait(true);
            if (!result.Ok)
            {
                ShowError($"Approve failed: {result.ErrorMessage}");
                return;
            }
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Approve failed");
            ShowError(ex.Message);
        }
    }

    private async void RejectClicked(object sender, RoutedEventArgs e)
    {
        if (PendingList.SelectedItem is not PendingPairingRequest selected) return;
        try
        {
            var result = await _pairing.RejectAsync(selected.RequestId).ConfigureAwait(true);
            if (!result.Ok)
            {
                ShowError($"Reject failed: {result.ErrorMessage}");
                return;
            }
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Reject failed");
            ShowError(ex.Message);
        }
    }

    private async void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (PairedList.SelectedItem is not PairedDevice selected) return;
        var confirm = MessageBox.Show(
            this,
            $"Remove pairing for '{selected.DisplayName ?? selected.DeviceId}'?",
            "OpenClaw",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK) return;

        try
        {
            var result = await _pairing.RemoveAsync(selected.DeviceId).ConfigureAwait(true);
            if (!result.Ok)
            {
                ShowError($"Remove failed: {result.ErrorMessage}");
                return;
            }
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Remove failed");
            ShowError(ex.Message);
        }
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Hide();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }

    private void ShowError(string message)
    {
        _logger.LogWarning("Pairing window error: {Message}", message);
        MessageBox.Show(this, message, "OpenClaw pairing", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
