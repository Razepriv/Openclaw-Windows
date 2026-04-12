using System.IO;
using System.Runtime.Versioning;
using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using OpenClaw.Core.Config;
using OpenClaw.Tray.Services;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// WebView2-hosted chat window. Points at the gateway's built-in WebChat
/// (<c>http://host:port/__openclaw__/webchat</c>) and keeps the view in sync
/// with the current connection status reported by <see cref="GatewayConnectionService"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class WebChatWindow : Window
{
    private readonly ConfigStore _configStore;
    private readonly GatewayConnectionService _connection;
    private readonly ILogger<WebChatWindow> _logger;
    private bool _webViewReady;
    private string? _lastUrl;

    public WebChatWindow(
        ConfigStore configStore,
        GatewayConnectionService connection,
        ILogger<WebChatWindow> logger)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        InitializeComponent();
        Loaded += OnLoaded;
        Closing += OnClosing;
        _connection.StatusChanged += OnConnectionStatusChanged;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var userDataFolder = Path.Combine(ConfigStore.DefaultDirectory, "WebView2");
            Directory.CreateDirectory(userDataFolder);
            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder).ConfigureAwait(true);
            await WebView.EnsureCoreWebView2Async(env).ConfigureAwait(true);
            _webViewReady = true;
            NavigateToGateway();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "WebView2 initialization failed");
            StatusText.Text = $"WebView2 failed to initialize: {ex.Message}";
        }
    }

    private void NavigateToGateway()
    {
        if (!_webViewReady) return;
        try
        {
            var config = _configStore.Load();
            var scheme = config.Gateway.Tls ? "https" : "http";
            var url = $"{scheme}://{config.Gateway.Host}:{config.Gateway.Port}/__openclaw__/webchat";
            if (!string.Equals(_lastUrl, url, StringComparison.Ordinal))
            {
                _lastUrl = url;
                WebView.CoreWebView2?.Navigate(url);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to navigate WebView2 to gateway");
            StatusText.Text = $"Could not load WebChat: {ex.Message}";
        }
    }

    private void OnConnectionStatusChanged(object? sender, GatewayConnectionStatus status)
    {
        Dispatcher.BeginInvoke(() =>
        {
            StatusText.Text = status switch
            {
                GatewayConnectionStatus.Idle => "Idle",
                GatewayConnectionStatus.Connecting => "Connecting to gateway...",
                GatewayConnectionStatus.Connected => "Connected",
                GatewayConnectionStatus.Reconnecting => "Reconnecting...",
                GatewayConnectionStatus.ConfigError => "Config error — open Settings",
                _ => "Unknown",
            };

            if (status == GatewayConnectionStatus.Connected)
            {
                NavigateToGateway();
            }
        });
    }

    private void ReloadClicked(object sender, RoutedEventArgs e)
    {
        if (_webViewReady)
        {
            WebView.CoreWebView2?.Reload();
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Keep the chat window instance alive — just hide it so re-opens are instant.
        e.Cancel = true;
        Hide();
    }
}
