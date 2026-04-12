using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Memory;
using OpenClaw.Tray.Services;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Phase 14: Transparent, always-on-top, borderless HUD overlay that sits in the
/// bottom-right corner of the primary screen showing live system status. Refreshes
/// every <see cref="RefreshIntervalSeconds"/> seconds via a <see cref="DispatcherTimer"/>.
///
/// Displayed metrics: connection status, last memory sync time, next cron run,
/// battery level, and idle time. All values are read from existing services
/// that are already in the DI graph.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class HudOverlayWindow : Window
{
    /// <summary>Refresh interval in seconds. Exposed as a constant for testability.</summary>
    public const int RefreshIntervalSeconds = 5;

    /// <summary>Margin from screen edge in device-independent pixels.</summary>
    public const double EdgeMargin = 16;

    private readonly GatewayConnectionService _connection;
    private readonly MemoryVaultSyncService _vaultSyncService;
    private readonly ILogger<HudOverlayWindow> _logger;
    private readonly DispatcherTimer _timer;

    public HudOverlayWindow(
        GatewayConnectionService connection,
        MemoryVaultSyncService vaultSyncService,
        ILogger<HudOverlayWindow> logger)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        _vaultSyncService = vaultSyncService ?? throw new ArgumentNullException(nameof(vaultSyncService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        InitializeComponent();

        Loaded += OnLoaded;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(RefreshIntervalSeconds),
        };
        _timer.Tick += OnTimerTick;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        PositionBottomRight();
        RefreshDisplay();
        _timer.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }

    private void PositionBottomRight()
    {
        Left = SystemParameters.WorkArea.Right - Width - EdgeMargin;
        Top = SystemParameters.WorkArea.Bottom - Height - EdgeMargin;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        try
        {
            RefreshDisplay();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HUD refresh failed");
        }
    }

    private void RefreshDisplay()
    {
        // Connection status
        ConnectionText.Text = _connection.CurrentStatus switch
        {
            GatewayConnectionStatus.Connected => "CONNECTED",
            GatewayConnectionStatus.Connecting => "CONNECTING",
            GatewayConnectionStatus.Reconnecting => "RECONNECTING",
            GatewayConnectionStatus.ConfigError => "CONFIG ERROR",
            GatewayConnectionStatus.Idle => "IDLE",
            _ => "UNKNOWN",
        };

        // Last memory vault sync
        var lastResult = _vaultSyncService.LastResult;
        LastSyncText.Text = lastResult is not null
            ? (lastResult.Ok ? $"{lastResult.EntriesWritten} entries" : "FAILED")
            : "NEVER";

        // Next cron — placeholder; the service does not expose next-run
        NextCronText.Text = "--";

        // Battery level via System.Windows.Forms.SystemInformation
        try
        {
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            var pct = (int)(power.BatteryLifePercent * 100);
            var charging = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online ? " (AC)" : "";
            BatteryText.Text = power.BatteryChargeStatus == System.Windows.Forms.BatteryChargeStatus.NoSystemBattery
                ? "N/A"
                : $"{pct}%{charging}";
        }
        catch
        {
            BatteryText.Text = "N/A";
        }

        // Idle time — use GetLastInputInfo via P/Invoke
        try
        {
            var idleMs = GetIdleTimeMs();
            var idleSpan = TimeSpan.FromMilliseconds(idleMs);
            IdleText.Text = idleSpan.TotalMinutes >= 1
                ? $"{(int)idleSpan.TotalMinutes}m {idleSpan.Seconds}s"
                : $"{idleSpan.Seconds}s";
        }
        catch
        {
            IdleText.Text = "N/A";
        }
    }

    private static uint GetIdleTimeMs()
    {
        var info = new NativeMethods.LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.LASTINPUTINFO>() };
        if (!NativeMethods.GetLastInputInfo(ref info))
        {
            return 0;
        }
        return (uint)Environment.TickCount - info.dwTime;
    }

    private static class NativeMethods
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    }
}
