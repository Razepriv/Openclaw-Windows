using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using System.Windows;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Phase 5 UI for viewing <c>channels.status</c> and triggering
/// <c>channels.logout</c>. Every row is one (channel, account) pair.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class ChannelsWindow : Window
{
    private readonly IChannelsClient _channels;
    private readonly ILogger<ChannelsWindow> _logger;

    public ObservableCollection<ChannelAccountRow> Rows { get; } = new();

    public ChannelsWindow(IChannelsClient channels, ILogger<ChannelsWindow> logger)
    {
        _channels = channels ?? throw new ArgumentNullException(nameof(channels));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeComponent();
        AccountsList.ItemsSource = Rows;
        Loaded += async (_, _) => await RefreshAsync(probe: false).ConfigureAwait(true);
        Closing += OnClosing;
    }

    public async Task RefreshAsync(bool probe)
    {
        try
        {
            StatusText.Text = probe ? "Probing channels…" : "Loading channels…";
            var snapshot = await _channels.GetStatusAsync(probe).ConfigureAwait(true);
            if (!snapshot.Ok)
            {
                StatusText.Text = $"channels.status failed: {snapshot.ErrorMessage}";
                return;
            }
            Rows.Clear();
            foreach (var channel in snapshot.Channels)
            {
                foreach (var account in channel.Accounts)
                {
                    Rows.Add(new ChannelAccountRow(channel, account));
                }
            }
            StatusText.Text = $"Loaded {Rows.Count} account(s) across {snapshot.Channels.Count} channel(s).";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh channels");
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e)
        => await RefreshAsync(probe: false).ConfigureAwait(true);

    private async void ProbeClicked(object sender, RoutedEventArgs e)
        => await RefreshAsync(probe: true).ConfigureAwait(true);

    private async void LogoutClicked(object sender, RoutedEventArgs e)
    {
        if (AccountsList.SelectedItem is not ChannelAccountRow row) return;
        var confirm = MessageBox.Show(
            this,
            $"Log out of {row.ChannelLabel} account '{row.Name ?? row.AccountId}'?",
            "OpenClaw",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK) return;

        try
        {
            var result = await _channels.LogoutAsync(row.ChannelId, row.AccountId).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"channels.logout failed: {result.ErrorMessage}";
                return;
            }
            StatusText.Text = $"Logged out '{row.AccountId}' from {row.ChannelLabel}.";
            await RefreshAsync(probe: false).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to logout channel {Channel}/{Account}", row.ChannelId, row.AccountId);
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Hide();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}

/// <summary>View-model row for the Channels list.</summary>
public sealed class ChannelAccountRow
{
    public ChannelAccountRow(ChannelSummary channel, ChannelAccountSnapshot account)
    {
        Channel = channel;
        Account = account;
    }

    public ChannelSummary Channel { get; }
    public ChannelAccountSnapshot Account { get; }

    public string ChannelId => Channel.ChannelId;
    public string ChannelLabel => Channel.Label ?? Channel.ChannelId;
    public string AccountId => Account.AccountId;
    public string? Name => Account.Name;

    public string EnabledDisplay => Account.Enabled switch
    {
        true => "yes",
        false => "no",
        _ => "—",
    };

    public string ConnectedDisplay => Account.Connected switch
    {
        true => "yes",
        false => "no",
        _ => "—",
    };

    public string HealthDisplay => Account.HealthState ?? "—";
    public string ModeDisplay => Account.Mode ?? "—";
}
