using System.IO;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using H.NotifyIcon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Memory;
using OpenClaw.Core.Update;
using OpenClaw.Node.Handlers;
using OpenClaw.Tray.Services;
using OpenClaw.Tray.Windows;

namespace OpenClaw.Tray.Tray;

/// <summary>
/// Owns the Windows system tray icon, its context menu, and the bridge between
/// the <see cref="SystemNotifyHandler"/> event and the native balloon/toast API.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TrayIconHost : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly GatewayConnectionService _connection;
    private readonly SystemNotifyHandler _notifyHandler;
    private readonly UpdateService _updateService;
    private readonly StagedUpdateDetector _stagedUpdateDetector;
    private readonly MemoryVaultSyncService _vaultSyncService;
    private readonly ILogger<TrayIconHost> _logger;
    private TaskbarIcon? _icon;
    private bool _disposed;

    public TrayIconHost(
        IServiceProvider services,
        GatewayConnectionService connection,
        SystemNotifyHandler notifyHandler,
        UpdateService updateService,
        StagedUpdateDetector stagedUpdateDetector,
        MemoryVaultSyncService vaultSyncService,
        ILogger<TrayIconHost> logger)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _notifyHandler = notifyHandler ?? throw new ArgumentNullException(nameof(notifyHandler));
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _stagedUpdateDetector = stagedUpdateDetector ?? throw new ArgumentNullException(nameof(stagedUpdateDetector));
        _vaultSyncService = vaultSyncService ?? throw new ArgumentNullException(nameof(vaultSyncService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public void Show()
    {
        if (_icon is not null) return;

        // Retrieve the TaskbarIcon defined in App.xaml.
        _icon = (TaskbarIcon)Application.Current.Resources["OpenClawTrayIcon"];
        _icon.ToolTipText = "OpenClaw (disconnected)";
        _icon.ContextMenu = BuildContextMenu();

        // Use H.NotifyIcon 2.x GeneratedIconSource so the icon renders
        // correctly without needing a bundled .ico file.
        _icon.IconSource = new H.NotifyIcon.GeneratedIconSource
        {
            Text = "OC",
            Foreground = System.Windows.Media.Brushes.White,
            Background = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(0, 140, 180)),
        };

        // Single-click the tray icon → open WebChat for the default session.
        // Double-click opens our HUD-themed MainWindow instead of the
        // gateway web dashboard. WebChat is still accessible from the
        // sidebar or the tray menu as "Gateway Dashboard".
        _icon.LeftClickCommand = new RelayCommand(_ => ShowMainWindow());

        // ForceCreate() calls Shell_NotifyIcon(NIM_ADD) immediately without
        // requiring the element to be in the WPF visual tree. This is needed
        // because the TaskbarIcon lives in Application.Resources, not a Window.
        _icon.ForceCreate(false);

        _connection.StatusChanged += OnConnectionStatusChanged;
        _notifyHandler.NotifyRequested += OnNotifyRequested;
        _updateService.UpdateAvailable += OnUpdateAvailable;
        _updateService.Start();
        _vaultSyncService.Start();

        // Phase 9: if a previous session staged an update file that the
        // user never applied, surface it in the tray so they can run
        // the installer or clean up the staging directory.
        try
        {
            var staged = _stagedUpdateDetector.Enumerate();
            if (staged.Count > 0)
            {
                var newest = staged[0];
                RunOnDispatcher(() =>
                    _icon?.ShowNotification(
                        title: "OpenClaw",
                        message: $"Update previously downloaded: {newest.FileName}. Run it from {_stagedUpdateDetector.StagingDirectory}."));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Staged update detection threw");
        }

        _logger.LogInformation("Tray icon shown");
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();

        menu.Items.Add(CreateMenuItem("Open OpenClaw", _ => ShowMainWindow()));
        menu.Items.Add(CreateMenuItem("Gateway Dashboard", _ => ShowWebChat()));
        menu.Items.Add(CreateMenuItem("Show Canvas", _ => ShowCanvas()));
        menu.Items.Add(CreateMenuItem("Open Settings", _ => ShowSettings()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("Discover gateways...", _ => ShowDiscovery()));
        menu.Items.Add(CreateMenuItem("Device pairing...", _ => ShowPairing()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("Sessions...", _ => ShowSessions()));
        menu.Items.Add(CreateMenuItem("Cron jobs...", _ => ShowCronEditor()));
        menu.Items.Add(CreateMenuItem("Channels...", _ => ShowChannels()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("Open Memory Vault", _ => OpenMemoryVault()));
        menu.Items.Add(CreateMenuItem("Sync Memory Now", _ => _ = SyncMemoryNowAsync()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("Remote gateways...", _ => ShowRemoteGateways()));
        menu.Items.Add(CreateMenuItem("Reconnect", _ => _ = _connection.StartAsync()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("Toggle HUD Overlay", _ => ToggleHudOverlay()));
        menu.Items.Add(CreateMenuItem("Check for updates...", _ => _ = CheckForUpdatesAsync()));
        menu.Items.Add(CreateMenuItem("About OpenClaw", _ => ShowAbout()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("Quit", _ => Application.Current.Shutdown()));
        return menu;
    }

    private void ShowMainWindow()
    {
        var window = _services.GetRequiredService<MainWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowCanvas()
    {
        var window = _services.GetRequiredService<CanvasHostWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowDiscovery()
    {
        var window = _services.GetRequiredService<DiscoveryWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowPairing()
    {
        var window = _services.GetRequiredService<PairingWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowSessions()
    {
        var window = _services.GetRequiredService<SessionsWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowCronEditor()
    {
        var window = _services.GetRequiredService<CronEditorWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowChannels()
    {
        var window = _services.GetRequiredService<ChannelsWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ToggleHudOverlay()
    {
        var window = _services.GetRequiredService<HudOverlayWindow>();
        RunOnDispatcher(() =>
        {
            if (window.IsVisible)
            {
                window.Hide();
            }
            else
            {
                window.Show();
            }
        });
    }

    private void ShowRemoteGateways()
    {
        var window = _services.GetRequiredService<RemoteGatewaysWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void OpenMemoryVault()
    {
        try
        {
            var config = _services.GetRequiredService<ConfigStore>().Load();
            var vaultPath = config.Node.MemoryVault.VaultPath;
            if (!Directory.Exists(vaultPath))
            {
                Directory.CreateDirectory(vaultPath);
            }
            // Try Obsidian URI protocol first; fall back to Explorer.
            try
            {
                var vaultName = new DirectoryInfo(vaultPath).Name;
                using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = $"obsidian://open?vault={Uri.EscapeDataString(vaultName)}",
                    UseShellExecute = true,
                });
            }
            catch
            {
                // Obsidian not installed — open the folder in Explorer.
                using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{vaultPath}\"",
                    UseShellExecute = false,
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to open memory vault");
        }
    }

    private async Task SyncMemoryNowAsync()
    {
        try
        {
            RunOnDispatcher(() => _icon?.ShowNotification(title: "OpenClaw", message: "Syncing memory vault..."));
            var result = await _vaultSyncService.SyncNowAsync().ConfigureAwait(false);

            var msg = result.Ok
                ? $"Memory synced: {result.EntriesWritten} entries to {result.VaultPath}"
                : $"Memory sync failed: {result.ErrorMessage}";
            RunOnDispatcher(() => _icon?.ShowNotification(title: "OpenClaw", message: msg));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Memory vault sync threw");
            RunOnDispatcher(() => _icon?.ShowNotification(title: "OpenClaw", message: $"Sync error: {ex.Message}"));
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        try
        {
            var result = await _updateService.CheckNowAsync().ConfigureAwait(true);
            if (result.IsUpdateAvailable)
            {
                RunOnDispatcher(() => ShowUpdateWindow(result));
                return;
            }
            var tooltip = result.Status switch
            {
                Core.Update.UpdateCheckStatus.UpToDate => $"OpenClaw is up to date ({result.CurrentVersion}).",
                Core.Update.UpdateCheckStatus.NoItems => "No releases for the current update channel.",
                Core.Update.UpdateCheckStatus.Failed => $"Update check failed: {result.ErrorMessage}",
                _ => "Update check completed.",
            };
            RunOnDispatcher(() => _icon?.ShowNotification(title: "OpenClaw", message: tooltip));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Manual update check threw");
        }
    }

    private void OnUpdateAvailable(object? sender, Core.Update.UpdateCheckResult result)
    {
        RunOnDispatcher(() => ShowUpdateWindow(result));
    }

    private void ShowUpdateWindow(Core.Update.UpdateCheckResult result)
    {
        var window = _services.GetRequiredService<UpdateAvailableWindow>();
        window.SetResult(result);
        if (!window.IsVisible)
        {
            window.Show();
        }
        window.Activate();
    }

    private static MenuItem CreateMenuItem(string header, Action<object?> onClick)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => onClick(null);
        return item;
    }

    private void ShowWebChat()
    {
        var window = _services.GetRequiredService<WebChatWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowSettings()
    {
        var window = _services.GetRequiredService<SettingsWindow>();
        RunOnDispatcher(() =>
        {
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
        });
    }

    private void ShowAbout()
    {
        var version = typeof(TrayIconHost).Assembly.GetName().Version?.ToString() ?? "0.0.0";
        RunOnDispatcher(() =>
            MessageBox.Show(
                $"OpenClaw for Windows\nVersion {version}\n\nPart of the OpenClaw personal AI assistant.",
                "About OpenClaw",
                MessageBoxButton.OK,
                MessageBoxImage.Information));
    }

    private void OnConnectionStatusChanged(object? sender, GatewayConnectionStatus status)
    {
        var text = status switch
        {
            GatewayConnectionStatus.Idle => "OpenClaw (idle)",
            GatewayConnectionStatus.Connecting => "OpenClaw (connecting...)",
            GatewayConnectionStatus.Connected => "OpenClaw (connected)",
            GatewayConnectionStatus.Reconnecting => "OpenClaw (reconnecting...)",
            GatewayConnectionStatus.ConfigError => "OpenClaw (config error)",
            _ => "OpenClaw",
        };
        RunOnDispatcher(() =>
        {
            if (_icon is not null) _icon.ToolTipText = text;
        });
    }

    private void OnNotifyRequested(object? sender, NotifyEventArgs e)
    {
        RunOnDispatcher(() =>
        {
            try
            {
                // H.NotifyIcon 2.x exposes ShowNotification(title, message). Icon kind
                // is passed in the text for now; Phase 2 will upgrade to a proper toast.
                _icon?.ShowNotification(title: e.Title, message: e.Body);
                e.Handled = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to show tray notification");
            }
        });
    }

    private static void RunOnDispatcher(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action, DispatcherPriority.Background);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _connection.StatusChanged -= OnConnectionStatusChanged;
        _notifyHandler.NotifyRequested -= OnNotifyRequested;
        _updateService.UpdateAvailable -= OnUpdateAvailable;
        _updateService.Stop();
        _vaultSyncService.Stop();
        _icon?.Dispose();
        _icon = null;
    }
}

/// <summary>
/// Minimal <see cref="System.Windows.Input.ICommand"/> used for tray actions.
/// </summary>
internal sealed class RelayCommand : System.Windows.Input.ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add { System.Windows.Input.CommandManager.RequerySuggested += value; }
        remove { System.Windows.Input.CommandManager.RequerySuggested -= value; }
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _execute(parameter);
}
