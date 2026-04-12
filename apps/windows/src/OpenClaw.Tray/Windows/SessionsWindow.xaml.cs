using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Phase 5 UI for browsing sessions and a rollup of cost/usage. Delegates
/// every gateway call to <see cref="ISessionsClient"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class SessionsWindow : Window
{
    private readonly ISessionsClient _sessions;
    private readonly ISessionsEventStream? _sessionsEvents;
    private readonly ILogger<SessionsWindow> _logger;
    private DateTimeOffset _lastLiveRefresh = DateTimeOffset.MinValue;

    public ObservableCollection<SessionRow> Rows { get; } = new();

    public SessionsWindow(
        ISessionsClient sessions,
        ILogger<SessionsWindow> logger,
        ISessionsEventStream? sessionsEvents = null)
    {
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _sessionsEvents = sessionsEvents;
        InitializeComponent();
        SessionsList.ItemsSource = Rows;
        Loaded += async (_, _) =>
        {
            await RefreshAsync().ConfigureAwait(true);
            await RefreshUsageAsync().ConfigureAwait(true);
        };
        Closing += OnClosing;

        // Phase 9: subscribe to live sessions.changed broadcasts and
        // trigger a throttled refresh when the window is visible.
        if (_sessionsEvents is not null)
        {
            _sessionsEvents.SessionsChanged += OnSessionsChanged;
        }
    }

    private void OnSessionsChanged(object? sender, SessionsChangedEvent e)
    {
        // Don't refresh for invisible windows — the list is re-fetched
        // on next show anyway — and rate-limit to avoid hammering the
        // gateway when the user has many sessions with active chats.
        if (!IsVisible) return;
        var now = DateTimeOffset.UtcNow;
        if (now - _lastLiveRefresh < TimeSpan.FromSeconds(2)) return;
        _lastLiveRefresh = now;

        Dispatcher.BeginInvoke(new Action(async () =>
        {
            try { await RefreshAsync().ConfigureAwait(true); }
            catch (Exception ex) { _logger.LogWarning(ex, "Live sessions refresh threw"); }
        }), DispatcherPriority.Background);
    }

    public async Task RefreshAsync()
    {
        try
        {
            StatusText.Text = "Loading sessions…";
            var result = await _sessions.ListAsync(
                limit: 100,
                includeDerivedTitles: true,
                includeLastMessage: true).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"sessions.list failed: {result.ErrorMessage}";
                return;
            }
            Rows.Clear();
            foreach (var summary in result.Sessions)
            {
                Rows.Add(new SessionRow(summary));
            }
            StatusText.Text = $"Loaded {Rows.Count} session(s).";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh sessions");
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    public async Task RefreshUsageAsync()
    {
        try
        {
            UsageText.Text = "Loading usage…";
            var result = await _sessions.GetUsageAsync(limit: 200).ConfigureAwait(true);
            if (!result.Ok)
            {
                UsageText.Text = $"sessions.usage failed: {result.ErrorMessage}";
                return;
            }
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(result.StartDate) && !string.IsNullOrEmpty(result.EndDate))
            {
                sb.AppendLine($"Range: {result.StartDate} – {result.EndDate}");
            }
            sb.AppendLine($"Sessions: {result.SessionCount}");
            if (result.TotalCost.HasValue)
            {
                sb.AppendLine($"Total cost: ${result.TotalCost.Value:0.####}");
            }
            if (result.TotalInputTokens.HasValue)
            {
                sb.AppendLine($"Input tokens: {result.TotalInputTokens.Value:N0}");
            }
            if (result.TotalOutputTokens.HasValue)
            {
                sb.AppendLine($"Output tokens: {result.TotalOutputTokens.Value:N0}");
            }
            UsageText.Text = sb.ToString().TrimEnd();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh usage");
            UsageText.Text = $"Error: {ex.Message}";
        }
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e)
        => await RefreshAsync().ConfigureAwait(true);

    private async void RefreshUsageClicked(object sender, RoutedEventArgs e)
        => await RefreshUsageAsync().ConfigureAwait(true);

    private async void SessionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SessionsList.SelectedItem is not SessionRow row)
        {
            PreviewText.Text = string.Empty;
            return;
        }
        try
        {
            PreviewText.Text = "Loading…";
            var result = await _sessions.PreviewAsync(
                new[] { row.Key },
                limit: 8,
                maxChars: 240).ConfigureAwait(true);
            if (!result.Ok)
            {
                PreviewText.Text = $"sessions.preview failed: {result.ErrorMessage}";
                return;
            }
            var preview = result.Previews.FirstOrDefault();
            if (preview is null || preview.Items.Count == 0)
            {
                PreviewText.Text = "(no messages)";
                return;
            }
            var sb = new StringBuilder();
            foreach (var item in preview.Items)
            {
                var role = string.IsNullOrEmpty(item.Role) ? "?" : item.Role;
                sb.Append('[').Append(role).Append("] ");
                sb.AppendLine(item.Text ?? string.Empty);
                sb.AppendLine();
            }
            PreviewText.Text = sb.ToString().TrimEnd();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to preview session {Key}", row.Key);
            PreviewText.Text = $"Error: {ex.Message}";
        }
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Hide();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Unsubscribe only on final close; the tray treats the window
        // as a singleton so Closing fires on every Hide call. We keep
        // the subscription alive across Hides to keep the "live" badge
        // responsive when the user re-opens the window.
        e.Cancel = true;
        Hide();
    }
}

/// <summary>View-model row for the sessions list.</summary>
public sealed class SessionRow
{
    public SessionRow(SessionSummary summary)
    {
        Summary = summary;
    }

    public SessionSummary Summary { get; }
    public string Key => Summary.Key;
    public string AgentId => Summary.AgentId ?? string.Empty;
    public string Title => Summary.Title ?? Summary.Label ?? "(untitled)";
    public string UpdatedDisplay => Summary.UpdatedAtMs.HasValue
        ? DateTimeOffset.FromUnixTimeMilliseconds(Summary.UpdatedAtMs.Value).LocalDateTime.ToString("g")
        : "—";
}
