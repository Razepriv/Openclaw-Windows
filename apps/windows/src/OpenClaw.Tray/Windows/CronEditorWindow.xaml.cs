using System.Collections.ObjectModel;
using System.Runtime.Versioning;
using System.Windows;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Phase 5 UI for managing cron jobs. Delegates every gateway call to
/// <see cref="ICronClient"/> so the window itself has no direct dependency
/// on <see cref="GatewayClient"/> and can survive reconnects.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class CronEditorWindow : Window
{
    private readonly ICronClient _cron;
    private readonly ILogger<CronEditorWindow> _logger;

    public ObservableCollection<CronJobRow> Rows { get; } = new();

    public CronEditorWindow(ICronClient cron, ILogger<CronEditorWindow> logger)
    {
        _cron = cron ?? throw new ArgumentNullException(nameof(cron));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        InitializeComponent();
        JobsList.ItemsSource = Rows;
        Loaded += async (_, _) => await RefreshAsync().ConfigureAwait(true);
        Closing += OnClosing;
    }

    public async Task RefreshAsync()
    {
        try
        {
            StatusText.Text = "Loading…";
            var result = await _cron.ListAsync(includeDisabled: true).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"cron.list failed: {result.ErrorMessage}";
                return;
            }
            Rows.Clear();
            foreach (var job in result.Jobs)
            {
                Rows.Add(new CronJobRow(job));
            }
            StatusText.Text = $"Loaded {Rows.Count} job(s).";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh cron jobs");
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private async void RefreshClicked(object sender, RoutedEventArgs e)
        => await RefreshAsync().ConfigureAwait(true);

    private async void RunClicked(object sender, RoutedEventArgs e)
    {
        if (JobsList.SelectedItem is not CronJobRow row) return;
        try
        {
            StatusText.Text = $"Running '{row.Name}'…";
            var result = await _cron.RunAsync(row.Id).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"cron.run failed: {result.ErrorMessage}";
                return;
            }
            StatusText.Text = $"Queued run for '{row.Name}'.";
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to run cron job {JobId}", row.Id);
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private async void RemoveClicked(object sender, RoutedEventArgs e)
    {
        if (JobsList.SelectedItem is not CronJobRow row) return;
        var confirm = MessageBox.Show(
            this,
            $"Remove cron job '{row.Name}'?",
            "OpenClaw",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK) return;

        try
        {
            var result = await _cron.RemoveAsync(row.Id).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"cron.remove failed: {result.ErrorMessage}";
                return;
            }
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove cron job {JobId}", row.Id);
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private async void ToggleEnabledClicked(object sender, RoutedEventArgs e)
    {
        if (JobsList.SelectedItem is not CronJobRow row) return;
        try
        {
            var patch = new CronJobPatch { Enabled = !row.Job.Enabled };
            var result = await _cron.UpdateAsync(row.Id, patch).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"cron.update failed: {result.ErrorMessage}";
                return;
            }
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to toggle cron job {JobId}", row.Id);
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private async void AddClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new CronAddDialog { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var create = dialog.BuildJob();
        if (create is null) return;

        try
        {
            var result = await _cron.AddAsync(create).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"cron.add failed: {result.ErrorMessage}";
                return;
            }
            StatusText.Text = $"Added '{create.Name}'.";
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add cron job");
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private async void EditClicked(object sender, RoutedEventArgs e)
    {
        if (JobsList.SelectedItem is not CronJobRow row) return;
        var dialog = new CronAddDialog { Owner = this };
        dialog.Title = "Edit Cron Job";
        dialog.PopulateFrom(row.Job);
        if (dialog.ShowDialog() != true) return;
        var create = dialog.BuildJob();
        if (create is null) return;

        // Use the update RPC so the job id stays stable. Build a patch
        // from the full CronJobCreate shape.
        var patch = new CronJobPatch
        {
            Name = create.Name,
            Description = create.Description,
            Enabled = create.Enabled,
            Schedule = create.Schedule,
            SessionTarget = create.SessionTarget,
            WakeMode = create.WakeMode,
            Payload = create.Payload,
        };

        try
        {
            var result = await _cron.UpdateAsync(row.Id, patch).ConfigureAwait(true);
            if (!result.Ok)
            {
                StatusText.Text = $"cron.update failed: {result.ErrorMessage}";
                return;
            }
            StatusText.Text = $"Updated '{create.Name}'.";
            await RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to edit cron job {JobId}", row.Id);
            StatusText.Text = $"Error: {ex.Message}";
        }
    }

    private void CloseClicked(object sender, RoutedEventArgs e) => Hide();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}

/// <summary>View-model row for the cron jobs list.</summary>
public sealed class CronJobRow
{
    public CronJobRow(CronJob job)
    {
        Job = job;
    }

    public CronJob Job { get; }
    public string Id => Job.Id;
    public string Name => Job.Name;
    public bool Enabled => Job.Enabled;
    public string ScheduleDescription => DescribeSchedule(Job.Schedule);
    public string PayloadDescription => Job.Payload?.Kind ?? "(none)";
    public string NextRunDisplay => Job.NextRunAtMs.HasValue
        ? DateTimeOffset.FromUnixTimeMilliseconds(Job.NextRunAtMs.Value).LocalDateTime.ToString("g")
        : "—";
    public string LastStatus => string.IsNullOrEmpty(Job.LastRunStatus) ? "—" : Job.LastRunStatus;

    private static string DescribeSchedule(CronSchedule? schedule)
    {
        if (schedule is null) return "(none)";
        return schedule.Kind switch
        {
            "at" => $"at {schedule.At}",
            "every" when schedule.EveryMs.HasValue => $"every {FormatInterval(schedule.EveryMs.Value)}",
            "cron" => $"cron {schedule.Expression}",
            _ => schedule.Kind,
        };
    }

    private static string FormatInterval(long ms)
    {
        var span = TimeSpan.FromMilliseconds(ms);
        if (span.TotalDays >= 1) return $"{span.TotalDays:0.##}d";
        if (span.TotalHours >= 1) return $"{span.TotalHours:0.##}h";
        if (span.TotalMinutes >= 1) return $"{span.TotalMinutes:0.##}m";
        return $"{span.TotalSeconds:0.##}s";
    }
}
