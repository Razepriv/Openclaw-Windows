using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using OpenClaw.Core.Node;
using OpenClaw.Core.Update;
using OpenClaw.Node.Handlers;

namespace OpenClaw.Node;

/// <summary>
/// DI extension registering every built-in Windows node capability handler.
/// </summary>
[SupportedOSPlatform("windows")]
public static class NodeServiceCollectionExtensions
{
    /// <summary>
    /// Register the built-in Windows node handlers, the dispatcher, and the
    /// required <see cref="IClipboardService"/> abstraction (the tray project
    /// provides a WPF implementation).
    /// </summary>
    public static IServiceCollection AddOpenClawWindowsNode(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<SystemRunHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<SystemRunHandler>());

        services.AddSingleton<SystemNotifyHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<SystemNotifyHandler>());

        services.AddSingleton<NotificationsPostHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<NotificationsPostHandler>());

        services.AddSingleton<ClipboardGetHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<ClipboardGetHandler>());

        services.AddSingleton<ClipboardSetHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<ClipboardSetHandler>());

        services.AddSingleton<ScreenSnapHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<ScreenSnapHandler>());

        // Phase 4 Canvas handlers — registered as INodeCommandHandler only when
        // an ICanvasHost is present in DI (the Tray project provides one).
        services.AddSingleton<CanvasPresentHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<CanvasPresentHandler>());

        services.AddSingleton<CanvasHideHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<CanvasHideHandler>());

        services.AddSingleton<CanvasNavigateHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<CanvasNavigateHandler>());

        services.AddSingleton<CanvasEvalHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<CanvasEvalHandler>());

        services.AddSingleton<CanvasSnapshotHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<CanvasSnapshotHandler>());

        // -------- Phase 6: system control ------------------------------------
        services.AddSingleton<SystemOpenUrlHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<SystemOpenUrlHandler>());

        services.AddSingleton<SystemOpenFileHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<SystemOpenFileHandler>());

        services.AddSingleton<SystemRevealHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<SystemRevealHandler>());

        services.AddSingleton<SystemLockHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<SystemLockHandler>());

        services.AddSingleton<SystemSleepHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<SystemSleepHandler>());

        // -------- Phase 6: media control -------------------------------------
        services.AddSingleton<MediaPlayPauseHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<MediaPlayPauseHandler>());

        services.AddSingleton<MediaNextHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<MediaNextHandler>());

        services.AddSingleton<MediaPreviousHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<MediaPreviousHandler>());

        // -------- Phase 6: volume --------------------------------------------
        services.AddSingleton<IMasterVolumeController, CoreAudioMasterVolumeController>();

        services.AddSingleton<VolumeGetHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<VolumeGetHandler>());

        services.AddSingleton<VolumeSetHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<VolumeSetHandler>());

        services.AddSingleton<VolumeMuteHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<VolumeMuteHandler>());

        // -------- Phase 6: device state --------------------------------------
        services.AddSingleton<BatteryStatusHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<BatteryStatusHandler>());

        services.AddSingleton<NetworkInfoHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<NetworkInfoHandler>());

        services.AddSingleton<IdleGetHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<IdleGetHandler>());

        // -------- Phase 12: voice-triggered self-update ----------------------
        services.AddSingleton<IUpdateApplier, LauncherBootstrapApplier>();

        services.AddSingleton<UpdateCheckHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<UpdateCheckHandler>());

        services.AddSingleton<UpdateDownloadHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<UpdateDownloadHandler>());

        services.AddSingleton<UpdateApplyHandler>();
        services.AddSingleton<INodeCommandHandler>(sp => sp.GetRequiredService<UpdateApplyHandler>());

        services.AddSingleton<NodeCommandDispatcher>();
        return services;
    }
}
