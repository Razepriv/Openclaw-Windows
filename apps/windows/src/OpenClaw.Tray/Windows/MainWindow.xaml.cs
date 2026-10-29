using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Gateway;
using OpenClaw.Tray.Services;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Phase 14 main hub window — replaces the gateway web dashboard as the
/// default double-click target. Built entirely in our futuristic HUD
/// theme with a sidebar for navigation and a built-in chat panel that
/// sends messages via <see cref="IAgentSender"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class MainWindow : Window
{
    private readonly IServiceProvider _services;
    private readonly IAgentSender _agent;
    private readonly GatewayConnectionService _connection;
    private readonly ILogger<MainWindow> _logger;

    public MainWindow(
        IServiceProvider services,
        IAgentSender agent,
        GatewayConnectionService connection,
        ILogger<MainWindow> logger)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _agent = agent ?? throw new ArgumentNullException(nameof(agent));
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeComponent();

        VersionText.Text = $"v{typeof(MainWindow).Assembly.GetName().Version}";
        _connection.StatusChanged += OnConnectionStatusChanged;
        UpdateConnectionStatus(_connection.CurrentStatus);

        Closing += OnClosing;
    }

    private void UpdateConnectionStatus(GatewayConnectionStatus status)
    {
        var text = status switch
        {
            GatewayConnectionStatus.Connected => "connected",
            GatewayConnectionStatus.Connecting => "connecting...",
            GatewayConnectionStatus.Reconnecting => "reconnecting...",
            GatewayConnectionStatus.ConfigError => "config error",
            _ => "disconnected",
        };
        var color = status switch
        {
            GatewayConnectionStatus.Connected => (Brush)FindResource("GoodAccent"),
            GatewayConnectionStatus.Connecting or
            GatewayConnectionStatus.Reconnecting => (Brush)FindResource("WarnAccent"),
            GatewayConnectionStatus.ConfigError => (Brush)FindResource("DangerAccent"),
            _ => (Brush)FindResource("Muted"),
        };
        ConnectionStatusText.Text = text;
        ConnectionStatusText.Foreground = color;
    }

    private void OnConnectionStatusChanged(object? sender, GatewayConnectionStatus status)
    {
        Dispatcher.BeginInvoke(() => UpdateConnectionStatus(status));
    }

    // ---- Chat ----

    private async void SendClicked(object sender, RoutedEventArgs e) => await SendMessageAsync();
    private async void ChatInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            await SendMessageAsync();
        }
    }

    private async Task SendMessageAsync()
    {
        var text = ChatInputBox.Text?.Trim();
        if (string.IsNullOrEmpty(text)) return;
        ChatInputBox.Text = string.Empty;

        // Show user message
        AddMessage("You", text, (Brush)FindResource("BrandAccent"));

        try
        {
            var result = await _agent.SendAsync(new AgentInvocation
            {
                Message = text,
                SessionKey = "main",
            }).ConfigureAwait(true);

            if (!result.Ok)
            {
                AddMessage("System", $"Error: {result.ErrorMessage}", (Brush)FindResource("DangerAccent"));
                return;
            }

            // Extract the reply text from the agent response
            var reply = ExtractReply(result.Payload);
            AddMessage("Assistant", reply, (Brush)FindResource("Foreground"));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send message");
            AddMessage("System", $"Send failed: {ex.Message}", (Brush)FindResource("DangerAccent"));
        }
    }

    private void AddMessage(string role, string text, Brush roleColor)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        var roleBlock = new TextBlock
        {
            Text = role,
            FontWeight = FontWeights.SemiBold,
            FontSize = 11,
            Foreground = roleColor,
            FontFamily = (FontFamily)FindResource("DataFont"),
            Margin = new Thickness(0, 0, 0, 2),
        };
        panel.Children.Add(roleBlock);

        var textBlock = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            Foreground = (Brush)FindResource("Foreground"),
            LineHeight = 22,
        };
        panel.Children.Add(textBlock);

        // Remove the placeholder text on first message
        if (MessagesPanel.Children.Count == 1 &&
            MessagesPanel.Children[0] is TextBlock placeholder &&
            placeholder.Text.StartsWith("Send a message"))
        {
            MessagesPanel.Children.Clear();
        }

        MessagesPanel.Children.Add(panel);
        MessagesScroller.ScrollToEnd();
    }

    private static string ExtractReply(JsonNode? payload)
    {
        if (payload is null) return "(no response)";
        // The agent RPC returns {runId, ...} — the actual reply comes
        // via the chat event stream. For simplicity in the hub window
        // we show the runId acknowledgement and surface what's available.
        if (payload is JsonObject obj)
        {
            var message = obj["message"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(message)) return message;

            var text = obj["text"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(text)) return text;

            var runId = obj["runId"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(runId))
            {
                return $"Message sent (run: {runId}). Check the gateway dashboard for the full response.";
            }
        }
        return payload.ToJsonString();
    }

    // ---- Navigation ----

    private void NavSessionsClicked(object sender, RoutedEventArgs e) => ShowWindow<SessionsWindow>();
    private void NavCronClicked(object sender, RoutedEventArgs e) => ShowWindow<CronEditorWindow>();
    private void NavChannelsClicked(object sender, RoutedEventArgs e) => ShowWindow<ChannelsWindow>();
    private void NavRemoteClicked(object sender, RoutedEventArgs e) => ShowWindow<RemoteGatewaysWindow>();
    private void NavPairingClicked(object sender, RoutedEventArgs e) => ShowWindow<PairingWindow>();
    private void NavDiscoveryClicked(object sender, RoutedEventArgs e) => ShowWindow<DiscoveryWindow>();
    private void NavMemoryClicked(object sender, RoutedEventArgs e)
    {
        // Trigger vault open via tray — reuse the existing OpenMemoryVault logic.
        try
        {
            var config = _services.GetRequiredService<OpenClaw.Core.Config.ConfigStore>().Load();
            var vaultPath = config.Node.MemoryVault.VaultPath;
            if (!System.IO.Directory.Exists(vaultPath))
                System.IO.Directory.CreateDirectory(vaultPath);
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{vaultPath}\"",
                UseShellExecute = false,
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to open vault");
        }
    }
    private void NavCanvasClicked(object sender, RoutedEventArgs e) => ShowWindow<CanvasHostWindow>();
    private void NavSettingsClicked(object sender, RoutedEventArgs e) => ShowWindow<SettingsWindow>();
    private void NavWebChatClicked(object sender, RoutedEventArgs e) => ShowWindow<WebChatWindow>();

    private void ShowWindow<T>() where T : Window
    {
        var window = _services.GetRequiredService<T>();
        if (!window.IsVisible) window.Show();
        window.Activate();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
