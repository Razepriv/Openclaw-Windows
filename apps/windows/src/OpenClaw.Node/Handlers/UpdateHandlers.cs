using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Node;
using OpenClaw.Core.Update;
using OpenClaw.Protocol;
using OpenClaw.Protocol.Nodes;

namespace OpenClaw.Node.Handlers;

/// <summary>
/// Phase 12 node handlers that expose the Phase 8 update chain to the
/// agent. Once registered, saying "Hey Jarvis, check for updates" or
/// "Jarvis, update yourself" resolves to tool calls the agent can
/// execute end-to-end.
///
/// - <c>update.check</c>   — queries the appcast via <see cref="IUpdateChecker"/>
/// - <c>update.download</c> — streams the latest enclosure via <see cref="IUpdateDownloader"/>
/// - <c>update.apply</c>   — schedules the launcher bootstrap via <see cref="IUpdateApplier"/>
///
/// Each handler takes a tight param schema and returns a JSON payload
/// the agent can reason about. Failures are mapped to standard
/// <see cref="NodeInvokeResult.Failure"/> envelopes; these handlers
/// never throw.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UpdateCheckHandler : INodeCommandHandler
{
    private readonly IUpdateChecker _checker;
    private readonly ILogger<UpdateCheckHandler> _logger;

    public UpdateCheckHandler(IUpdateChecker checker, ILogger<UpdateCheckHandler>? logger = null)
    {
        _checker = checker ?? throw new ArgumentNullException(nameof(checker));
        _logger = logger ?? NullLogger<UpdateCheckHandler>.Instance;
    }

    public string Command => "update.check";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "update.check",
        Description = "Check the configured appcast feed for a newer OpenClaw release.",
        Interactive = false,
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        UpdateCheckParams? p = null;
        try
        {
            p = parameters?.Deserialize<UpdateCheckParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid update.check params: {ex.Message}");
        }

        var feedUrl = p?.FeedUrl ?? "https://openclaw.ai/appcast-windows.xml";
        var channel = string.IsNullOrWhiteSpace(p?.Channel) ? "stable" : p!.Channel!;
        var current = ResolveCurrentVersion();

        UpdateCheckResult result;
        try
        {
            result = await _checker.CheckAsync(feedUrl, current, channel, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "update.check threw");
            return NodeInvokeResult.Failure("CHECK_FAILED", ex.Message);
        }

        var payload = JsonSerializer.SerializeToNode(new UpdateCheckResultDto
        {
            Status = result.Status.ToString().ToLowerInvariant(),
            IsUpdateAvailable = result.IsUpdateAvailable,
            CurrentVersion = result.CurrentVersion.ToString(),
            Channel = result.Channel,
            LatestVersion = result.LatestItem?.Version,
            LatestShortVersion = result.LatestItem?.ShortVersion,
            PublishedAt = result.LatestItem?.PublishedAt?.ToString("O"),
            DownloadUrl = result.LatestItem?.DownloadUrl,
            DownloadLength = result.LatestItem?.DownloadLength,
            Sha256 = result.LatestItem?.Sha256,
            ErrorCode = result.ErrorCode,
            ErrorMessage = result.ErrorMessage,
        }, ProtocolJson.Options);
        return NodeInvokeResult.Success(payload);
    }

    private static Version ResolveCurrentVersion()
    {
        return typeof(UpdateCheckHandler).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
    }

    internal sealed class UpdateCheckParams
    {
        [JsonPropertyName("feedUrl")]
        public string? FeedUrl { get; init; }

        [JsonPropertyName("channel")]
        public string? Channel { get; init; }
    }

    internal sealed class UpdateCheckResultDto
    {
        [JsonPropertyName("status")]
        public required string Status { get; init; }

        [JsonPropertyName("isUpdateAvailable")]
        public required bool IsUpdateAvailable { get; init; }

        [JsonPropertyName("currentVersion")]
        public required string CurrentVersion { get; init; }

        [JsonPropertyName("channel")]
        public required string Channel { get; init; }

        [JsonPropertyName("latestVersion")]
        public string? LatestVersion { get; init; }

        [JsonPropertyName("latestShortVersion")]
        public string? LatestShortVersion { get; init; }

        [JsonPropertyName("publishedAt")]
        public string? PublishedAt { get; init; }

        [JsonPropertyName("downloadUrl")]
        public string? DownloadUrl { get; init; }

        [JsonPropertyName("downloadLength")]
        public long? DownloadLength { get; init; }

        [JsonPropertyName("sha256")]
        public string? Sha256 { get; init; }

        [JsonPropertyName("errorCode")]
        public string? ErrorCode { get; init; }

        [JsonPropertyName("errorMessage")]
        public string? ErrorMessage { get; init; }
    }
}

/// <summary>
/// <c>update.download</c> — download the latest release artifact into
/// the staging directory and return its file path. Runs its own
/// check-then-download cycle so the agent can call either
/// <c>update.download</c> directly or <c>update.check</c> first.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UpdateDownloadHandler : INodeCommandHandler
{
    private readonly IUpdateChecker _checker;
    private readonly IUpdateDownloader _downloader;
    private readonly ILogger<UpdateDownloadHandler> _logger;

    public UpdateDownloadHandler(
        IUpdateChecker checker,
        IUpdateDownloader downloader,
        ILogger<UpdateDownloadHandler>? logger = null)
    {
        _checker = checker ?? throw new ArgumentNullException(nameof(checker));
        _downloader = downloader ?? throw new ArgumentNullException(nameof(downloader));
        _logger = logger ?? NullLogger<UpdateDownloadHandler>.Instance;
    }

    public string Command => "update.download";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "update.download",
        Description = "Download the latest OpenClaw release artifact and stage it locally.",
        Interactive = false,
    };

    public async Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        UpdateCheckHandler.UpdateCheckParams? p = null;
        try
        {
            p = parameters?.Deserialize<UpdateCheckHandler.UpdateCheckParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid update.download params: {ex.Message}");
        }

        var feedUrl = p?.FeedUrl ?? "https://openclaw.ai/appcast-windows.xml";
        var channel = string.IsNullOrWhiteSpace(p?.Channel) ? "stable" : p!.Channel!;
        var current = typeof(UpdateDownloadHandler).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);

        UpdateCheckResult checkResult;
        try
        {
            checkResult = await _checker.CheckAsync(feedUrl, current, channel, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return NodeInvokeResult.Failure("CHECK_FAILED", ex.Message);
        }

        if (!checkResult.IsUpdateAvailable || checkResult.LatestItem is null)
        {
            return NodeInvokeResult.Failure("NO_UPDATE", $"No update available on channel '{channel}' (status: {checkResult.Status})");
        }

        UpdateDownloadResult downloadResult;
        try
        {
            downloadResult = await _downloader.DownloadAsync(checkResult.LatestItem, progress: null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "update.download threw");
            return NodeInvokeResult.Failure("DOWNLOAD_FAILED", ex.Message);
        }

        if (!downloadResult.Ok)
        {
            return NodeInvokeResult.Failure(
                downloadResult.ErrorCode ?? "DOWNLOAD_FAILED",
                downloadResult.ErrorMessage ?? "download failed");
        }

        var payload = JsonSerializer.SerializeToNode(new UpdateDownloadDto
        {
            FilePath = downloadResult.FilePath!,
            Length = downloadResult.Length ?? 0,
            Sha256 = downloadResult.Sha256 ?? string.Empty,
            Version = checkResult.LatestItem.Version,
        }, ProtocolJson.Options);
        return NodeInvokeResult.Success(payload);
    }

    internal sealed class UpdateDownloadDto
    {
        [JsonPropertyName("filePath")]
        public required string FilePath { get; init; }

        [JsonPropertyName("length")]
        public required long Length { get; init; }

        [JsonPropertyName("sha256")]
        public required string Sha256 { get; init; }

        [JsonPropertyName("version")]
        public required string Version { get; init; }
    }
}

/// <summary>
/// <c>update.apply</c> — schedule an in-place swap via the Phase 12
/// launcher bootstrap. The agent passes the staged file path returned
/// by <c>update.download</c>; the handler writes a PowerShell helper
/// to %TEMP% and spawns it hidden. The caller is expected to close
/// the tray shortly after a success response so the helper can swap
/// the running exe.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UpdateApplyHandler : INodeCommandHandler
{
    private readonly IUpdateApplier _applier;
    private readonly ILogger<UpdateApplyHandler> _logger;

    public UpdateApplyHandler(IUpdateApplier applier, ILogger<UpdateApplyHandler>? logger = null)
    {
        _applier = applier ?? throw new ArgumentNullException(nameof(applier));
        _logger = logger ?? NullLogger<UpdateApplyHandler>.Instance;
    }

    public string Command => "update.apply";

    public NodeCommandDescriptor Descriptor { get; } = new()
    {
        Name = "update.apply",
        Description = "Schedule an in-place update swap and restart of OpenClaw.",
        Interactive = true,
    };

    public Task<NodeInvokeResult> HandleAsync(
        JsonNode? parameters,
        NodeCommandContext context,
        CancellationToken cancellationToken)
    {
        UpdateApplyParams? p = null;
        try
        {
            p = parameters?.Deserialize<UpdateApplyParams>(ProtocolJson.Options);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", $"Invalid update.apply params: {ex.Message}"));
        }

        if (p is null || string.IsNullOrWhiteSpace(p.FilePath))
        {
            return Task.FromResult(NodeInvokeResult.Failure("BAD_PARAMS", "update.apply requires filePath"));
        }

        if (!File.Exists(p.FilePath))
        {
            return Task.FromResult(NodeInvokeResult.Failure("NOT_FOUND", $"Staged artifact not found: {p.FilePath}"));
        }

        UpdateApplyResult result;
        try
        {
            result = _applier.ScheduleApply(p.FilePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "update.apply threw");
            return Task.FromResult(NodeInvokeResult.Failure("APPLY_FAILED", ex.Message));
        }

        if (!result.Ok)
        {
            return Task.FromResult(NodeInvokeResult.Failure(
                result.ErrorCode ?? "APPLY_FAILED",
                result.ErrorMessage ?? "apply failed"));
        }

        var payload = JsonSerializer.SerializeToNode(new UpdateApplyDto
        {
            Scheduled = true,
            HelperScriptPath = result.HelperScriptPath!,
            HelperProcessId = result.HelperProcessId,
        }, ProtocolJson.Options);
        return Task.FromResult(NodeInvokeResult.Success(payload));
    }

    internal sealed class UpdateApplyParams
    {
        [JsonPropertyName("filePath")]
        public string? FilePath { get; init; }
    }

    internal sealed class UpdateApplyDto
    {
        [JsonPropertyName("scheduled")]
        public required bool Scheduled { get; init; }

        [JsonPropertyName("helperScriptPath")]
        public required string HelperScriptPath { get; init; }

        [JsonPropertyName("helperProcessId")]
        public int? HelperProcessId { get; init; }
    }
}
