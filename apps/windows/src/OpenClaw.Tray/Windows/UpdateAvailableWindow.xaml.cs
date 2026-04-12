using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Update;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Notification window shown when <see cref="UpdateService"/> detects a
/// newer release. Presents the version, publish date, release notes,
/// and four actions: Skip this version, Later, Open release page,
/// Download. The Download flow delegates to
/// <see cref="IUpdateDownloader"/> and surfaces progress inline.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class UpdateAvailableWindow : Window
{
    private readonly IUpdateDownloader _downloader;
    private readonly ConfigStore _configStore;
    private readonly ILogger<UpdateAvailableWindow> _logger;
    private UpdateCheckResult? _result;
    private CancellationTokenSource? _downloadCts;

    public UpdateAvailableWindow(
        IUpdateDownloader downloader,
        ConfigStore configStore,
        ILogger<UpdateAvailableWindow> logger)
    {
        _downloader = downloader ?? throw new ArgumentNullException(nameof(downloader));
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeComponent();
        Closing += OnClosing;
    }

    /// <summary>Populate the window with a new update check result before showing it.</summary>
    public void SetResult(UpdateCheckResult result)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        var item = result.LatestItem;
        if (item is null)
        {
            VersionText.Text = "No update details available.";
            return;
        }
        VersionText.Text = $"Version {item.ShortVersion ?? item.Version} (you have {result.CurrentVersion}).";
        PublishedText.Text = item.PublishedAt?.LocalDateTime.ToString("g") ?? string.Empty;
        ReleaseNotesText.Text = StripHtml(item.ReleaseNotesHtml) ?? "(no release notes)";
        StatusText.Text = string.Empty;
    }

    private void SkipClicked(object sender, RoutedEventArgs e)
    {
        if (_result?.LatestItem is null) { Hide(); return; }
        try
        {
            var config = _configStore.Load();
            config.Node.Update.SkippedVersion = _result.LatestItem.Version;
            _configStore.Save(config);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist skipped version");
        }
        Hide();
    }

    private void LaterClicked(object sender, RoutedEventArgs e) => Hide();

    private void OpenPageClicked(object sender, RoutedEventArgs e)
    {
        var url = _result?.LatestItem?.ReleaseNotesUrl;
        if (string.IsNullOrEmpty(url))
        {
            StatusText.Text = "No release notes URL in the feed.";
            return;
        }
        try
        {
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to open release notes url");
            StatusText.Text = $"Could not open url: {ex.Message}";
        }
    }

    private async void DownloadClicked(object sender, RoutedEventArgs e)
    {
        var item = _result?.LatestItem;
        if (item is null || string.IsNullOrEmpty(item.DownloadUrl))
        {
            StatusText.Text = "This release has no download URL.";
            return;
        }
        _downloadCts?.Cancel();
        _downloadCts = new CancellationTokenSource();

        var progress = new Progress<UpdateDownloadProgress>(p =>
        {
            if (p.Percent is double pct)
            {
                StatusText.Text = $"Downloading… {pct:0.0}% ({p.BytesDownloaded:N0} / {p.TotalBytes:N0} bytes)";
            }
            else
            {
                StatusText.Text = $"Downloading… {p.BytesDownloaded:N0} bytes";
            }
        });

        try
        {
            StatusText.Text = "Starting download…";
            var result = await _downloader.DownloadAsync(item, progress, _downloadCts.Token).ConfigureAwait(true);
            if (result.Ok)
            {
                StatusText.Text = $"Downloaded to {result.FilePath} (SHA-256 {result.Sha256?[..12]}…). Close OpenClaw and run the installer to apply.";
            }
            else
            {
                StatusText.Text = $"Download failed: {result.ErrorCode} {result.ErrorMessage}";
            }
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Download cancelled.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Update download failed");
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        _downloadCts?.Cancel();
        Hide();
    }

    /// <summary>
    /// Naive HTML → plain text. Strips tags and unescapes a handful of
    /// common entities. Keeps the window dependency-free — a full HTML
    /// renderer would require shipping a richer control.
    /// </summary>
    public static string? StripHtml(string? html)
    {
        if (string.IsNullOrEmpty(html)) return null;
        // Replace <br> and </p> with newlines before stripping tags so
        // paragraph breaks survive.
        var withBreaks = Regex.Replace(html, @"<br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
        withBreaks = Regex.Replace(withBreaks, @"</p\s*>", "\n\n", RegexOptions.IgnoreCase);
        var noTags = Regex.Replace(withBreaks, @"<[^>]+>", string.Empty);
        return noTags
            .Replace("&amp;", "&")
            .Replace("&lt;", "<")
            .Replace("&gt;", ">")
            .Replace("&quot;", "\"")
            .Replace("&#39;", "'")
            .Replace("&nbsp;", " ")
            .Trim();
    }
}
