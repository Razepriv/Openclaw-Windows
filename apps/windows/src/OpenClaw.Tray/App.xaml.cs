using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenClaw.Tray.Services;
using OpenClaw.Tray.Tray;
using OpenClaw.Tray.Voice;

namespace OpenClaw.Tray;

/// <summary>
/// WPF <see cref="Application"/> subtype wired to the host DI container.
/// Owns the tray icon for the process lifetime and cleans it up on exit.
/// </summary>
public partial class App : Application
{
    private readonly IServiceProvider _services;
    private TrayIconHost? _trayHost;
    private GatewayConnectionService? _connection;
    private VoiceWakeService? _voiceWake;
    private TalkModeService? _talkMode;
    private ConfigWatcherHost? _configWatcherHost;

    public App(IServiceProvider services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        InitializeComponent();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _trayHost = _services.GetRequiredService<TrayIconHost>();
        _trayHost.Show();

        _connection = _services.GetRequiredService<GatewayConnectionService>();
        _ = _connection.StartAsync();

        _configWatcherHost = _services.GetRequiredService<ConfigWatcherHost>();
        _configWatcherHost.Start();

        _voiceWake = _services.GetRequiredService<VoiceWakeService>();
        _ = _voiceWake.StartAsync();

        _talkMode = _services.GetRequiredService<TalkModeService>();
        _ = _talkMode.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _talkMode?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
            _voiceWake?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
            _configWatcherHost?.Dispose();
            _connection?.Stop();
            _trayHost?.Dispose();
        }
        finally
        {
            base.OnExit(e);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var logger = _services.GetService<ILoggerFactory>()?.CreateLogger<App>();
        logger?.LogError(e.Exception, "Unhandled dispatcher exception");
        e.Handled = true;
    }
}
