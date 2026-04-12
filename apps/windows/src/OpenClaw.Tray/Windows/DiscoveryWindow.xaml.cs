using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Discovery;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Live list of gateways discovered via <see cref="IGatewayDiscovery"/>.
/// Double-click a row or click "Use selected" to populate the gateway
/// host/port/TLS in <c>openclaw.json</c> and trigger a reconnect.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class DiscoveryWindow : Window
{
    private readonly IGatewayDiscovery _discovery;
    private readonly ConfigStore _configStore;
    private readonly ILogger<DiscoveryWindow> _logger;
    public ObservableCollection<DiscoveredGateway> Gateways { get; } = new();

    public DiscoveryWindow(
        IGatewayDiscovery discovery,
        ConfigStore configStore,
        ILogger<DiscoveryWindow> logger)
    {
        _discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeComponent();
        GatewaysList.ItemsSource = Gateways;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _discovery.Discovered += OnDiscovered;
        _discovery.Lost += OnLost;
        try
        {
            await _discovery.StartAsync().ConfigureAwait(true);
            StatusText.Text = "Browsing for gateways on the local network...";
            // Seed from any already-known entries.
            foreach (var g in _discovery.Current)
            {
                AddOrUpdate(g);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start gateway discovery");
            StatusText.Text = $"Discovery failed: {ex.Message}";
        }
    }

    private void OnDiscovered(object? sender, DiscoveredGateway gateway)
    {
        Dispatcher.BeginInvoke(() => AddOrUpdate(gateway), DispatcherPriority.Background);
    }

    private void OnLost(object? sender, string id)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var existing = Gateways.FirstOrDefault(g => g.Id == id);
            if (existing is not null) Gateways.Remove(existing);
            UpdateStatus();
        }, DispatcherPriority.Background);
    }

    private void AddOrUpdate(DiscoveredGateway gateway)
    {
        var idx = IndexOfId(gateway.Id);
        if (idx >= 0)
        {
            Gateways[idx] = gateway;
        }
        else
        {
            Gateways.Add(gateway);
        }
        UpdateStatus();
    }

    private int IndexOfId(string id)
    {
        for (int i = 0; i < Gateways.Count; i++)
        {
            if (Gateways[i].Id == id) return i;
        }
        return -1;
    }

    private void UpdateStatus()
    {
        StatusText.Text = Gateways.Count switch
        {
            0 => "No gateways found yet — make sure one is running on the same network.",
            1 => "1 gateway found.",
            _ => $"{Gateways.Count} gateways found.",
        };
    }

    private void UseSelectedClicked(object sender, RoutedEventArgs e)
    {
        if (GatewaysList.SelectedItem is not DiscoveredGateway picked)
        {
            StatusText.Text = "Select a gateway first.";
            return;
        }

        try
        {
            var config = _configStore.Load();
            config.Gateway.Host = picked.Host;
            config.Gateway.Port = picked.Port;
            config.Gateway.Tls = picked.Tls;
            _configStore.Save(config);
            StatusText.Text = $"Saved: {picked.Host}:{picked.Port}{(picked.Tls ? " (wss)" : string.Empty)}";
            Hide();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist picked gateway");
            StatusText.Text = $"Save failed: {ex.Message}";
        }
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Hide();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _discovery.Discovered -= OnDiscovered;
        _discovery.Lost -= OnLost;
        e.Cancel = true;
        Hide();
    }
}
