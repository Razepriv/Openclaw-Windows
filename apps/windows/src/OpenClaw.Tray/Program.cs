using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Canvas;
using OpenClaw.Core.Config;
using OpenClaw.Core.Discovery;
using OpenClaw.Core.Gateway;
using OpenClaw.Core.Memory;
using OpenClaw.Core.Remote;
using OpenClaw.Core.Security;
using OpenClaw.Core.Update;
using OpenClaw.Node;
using OpenClaw.Node.Discovery;
using OpenClaw.Node.Handlers;
using OpenClaw.Node.Voice;
using OpenClaw.Tray.Services;
using OpenClaw.Tray.Tray;
using OpenClaw.Tray.Voice;
using OpenClaw.Tray.Windows;

namespace OpenClaw.Tray;

/// <summary>
/// Manual WPF entry point. Bootstraps the full DI graph for Phases 1–4,
/// enforces single-instance execution, and hands control to the WPF message
/// loop via <see cref="App"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public static class Program
{
    private const string SingleInstanceMutexName = "OpenClawTraySingleInstance_{0B45C9D3-7E2F-4C8C-8FDA-EB1A05B5F0AF}";

    [STAThread]
    public static int Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            return 0;
        }

        var services = BuildServiceProvider();

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("OpenClaw.Tray");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                logger.LogCritical(ex, "AppDomain unhandled exception");
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            logger.LogError(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        var app = new App(services);
        return app.Run();
    }

    /// <summary>
    /// Compose the full service graph for Phases 1 through 4.
    /// </summary>
    private static ServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();

        // -------- Logging ------------------------------------------------------
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddDebug();
            builder.AddSimpleConsole(options =>
            {
                options.IncludeScopes = false;
                options.SingleLine = true;
                options.TimestampFormat = "HH:mm:ss ";
            });
        });

        // -------- Config + credentials (Phase 10) ------------------------------
        // Wire a DPAPI protector into the ConfigStore so gateway tokens
        // persisted to openclaw.json are encrypted under the current Windows
        // user. Load() decrypts; Save() re-encrypts. Phase 1 plaintext
        // tokens are automatically re-protected on the next save.
        ISecretProtector protector = new DpapiSecretProtector();
        services.AddSingleton(protector);
        var configStore = new ConfigStore(protector: protector);
        services.AddSingleton(configStore);
        services.AddSingleton<ConfigWatcher>();
        services.AddSingleton<ConfigWatcherHost>();

        // Expose CanvasConfig as a singleton resolved from the config store so
        // handlers can inject it without touching the store directly.
        services.AddSingleton(sp =>
        {
            var store = sp.GetRequiredService<ConfigStore>();
            return store.Load().Node.Canvas;
        });

        // -------- Node handlers + dispatcher ----------------------------------
        services.AddOpenClawWindowsNode();
        services.AddSingleton<IClipboardService, WpfClipboardService>();

        // -------- Gateway client bootstrap -------------------------------------
        services.AddSingleton<GatewayConnectionService>();
        services.AddSingleton<IAgentSender>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<IChatSender>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<ITalkSpeaker>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<IChatEventStream>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<IPairingClient>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<IPairingEventStream>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<IHealthClient>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<ICronClient>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<ISessionsClient>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<ISessionsEventStream>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<IChannelsClient>(sp => sp.GetRequiredService<GatewayConnectionService>());
        services.AddSingleton<IMemoryVaultClient>(sp => sp.GetRequiredService<GatewayConnectionService>());

        // -------- Voice Wake (Phase 2) -----------------------------------------
        services.AddSingleton<IChimePlayer, SystemSoundsChimePlayer>();
        services.AddSingleton<VoiceWakeOverlayWindow>();
        services.AddSingleton<VoiceWakeService>();

        // -------- Talk Mode (Phase 3) ------------------------------------------
        services.AddSingleton<TalkModeService>();

        // -------- Canvas host (Phase 4) ----------------------------------------
        services.AddSingleton<CanvasHostWindow>();
        services.AddSingleton<ICanvasHost>(sp => sp.GetRequiredService<CanvasHostWindow>());

        // -------- Discovery (Phase 4) ------------------------------------------
        services.AddSingleton<IGatewayDiscovery>(sp =>
            new ZeroconfGatewayDiscovery(sp.GetService<ILogger<ZeroconfGatewayDiscovery>>()));

        // -------- Remote gateway access (Phase 7) ------------------------------
        services.AddSingleton<IGatewayProfileStore, GatewayProfileStore>();
        services.AddSingleton<ITailscaleClient>(_ => new TailscaleClient());
        services.AddSingleton<ISshTunnelManager>(sp =>
            new SshTunnelManager(sp.GetService<ILogger<SshTunnelManager>>()));

        // -------- Auto-update (Phase 8) ----------------------------------------
        services.AddSingleton<IUpdateChecker>(_ => new UpdateChecker());
        services.AddSingleton<IUpdateDownloader>(_ => new UpdateDownloader());
        services.AddSingleton<UpdateService>();
        services.AddSingleton(_ => new StagedUpdateDetector());

        // -------- Auto-start at sign-in (Phase 11) -----------------------------
        services.AddSingleton<IAutoStartManager>(sp =>
            new WindowsAutoStartManager(sp.GetService<ILogger<WindowsAutoStartManager>>()));

        // -------- Memory vault sync (Phase 13) ---------------------------------
        services.AddSingleton<MemoryVaultSyncService>();

        // -------- WPF Tray surfaces --------------------------------------------
        services.AddSingleton<TrayIconHost>();
        services.AddSingleton<WebChatWindow>();
        services.AddSingleton<SettingsWindow>();
        services.AddSingleton<PairingWindow>();
        services.AddSingleton<DiscoveryWindow>();
        services.AddSingleton<CronEditorWindow>();
        services.AddSingleton<SessionsWindow>();
        services.AddSingleton<ChannelsWindow>();
        services.AddSingleton<RemoteGatewaysWindow>();
        services.AddSingleton<UpdateAvailableWindow>();
        services.AddSingleton<HudOverlayWindow>();
        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider();
    }
}
