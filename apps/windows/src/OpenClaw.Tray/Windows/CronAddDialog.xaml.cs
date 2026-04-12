using System.Globalization;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Minimal modal dialog for creating a new cron job. Builds a
/// <see cref="CronJobCreate"/> from the entered values; the caller is
/// responsible for sending it via <see cref="ICronClient.AddAsync"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class CronAddDialog : Window
{
    public CronAddDialog()
    {
        InitializeComponent();
    }

    public CronJobCreate? BuildJob()
    {
        var name = NameTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show(this, "Name is required.", "OpenClaw",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var kind = GetTag(KindComboBox) ?? "every";
        CronSchedule schedule;
        try
        {
            switch (kind)
            {
                case "every":
                    if (!long.TryParse(EveryMsTextBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var everyMs) || everyMs <= 0)
                    {
                        throw new InvalidOperationException("Every (milliseconds) must be a positive integer.");
                    }
                    schedule = CronSchedule.CreateEvery(everyMs);
                    break;
                case "cron":
                    if (string.IsNullOrWhiteSpace(CronExprTextBox.Text))
                    {
                        throw new InvalidOperationException("Cron expression is required for kind=cron.");
                    }
                    schedule = CronSchedule.CreateExpression(CronExprTextBox.Text.Trim());
                    break;
                case "at":
                    if (string.IsNullOrWhiteSpace(AtTextBox.Text))
                    {
                        throw new InvalidOperationException("Absolute timestamp is required for kind=at.");
                    }
                    schedule = CronSchedule.CreateAt(AtTextBox.Text.Trim());
                    break;
                default:
                    throw new InvalidOperationException($"Unknown schedule kind: {kind}");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "OpenClaw",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var payloadKind = GetTag(PayloadKindComboBox) ?? "agentTurn";
        var message = MessageTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(message))
        {
            MessageBox.Show(this, "Message / event text is required.", "OpenClaw",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        CronPayload payload = payloadKind switch
        {
            "systemEvent" => CronPayload.SystemEvent(message),
            _ => CronPayload.AgentTurn(message),
        };

        return new CronJobCreate
        {
            Name = name,
            Description = string.IsNullOrWhiteSpace(DescriptionTextBox.Text) ? null : DescriptionTextBox.Text.Trim(),
            Enabled = EnabledCheckBox.IsChecked == true,
            Schedule = schedule,
            SessionTarget = GetTag(SessionTargetComboBox) ?? "main",
            WakeMode = GetTag(WakeModeComboBox) ?? "next-heartbeat",
            Payload = payload,
        };
    }

    /// <summary>
    /// Phase 12 A4: pre-populate from an existing <see cref="CronJob"/>
    /// so the dialog can serve as an edit form too.
    /// </summary>
    public void PopulateFrom(CronJob job)
    {
        NameTextBox.Text = job.Name;
        DescriptionTextBox.Text = job.Description ?? string.Empty;
        EnabledCheckBox.IsChecked = job.Enabled;

        if (job.Schedule is not null)
        {
            SelectTag(KindComboBox, job.Schedule.Kind);
            if (job.Schedule.EveryMs.HasValue)
            {
                EveryMsTextBox.Text = job.Schedule.EveryMs.Value.ToString(CultureInfo.InvariantCulture);
            }
            CronExprTextBox.Text = job.Schedule.Expression ?? string.Empty;
            AtTextBox.Text = job.Schedule.At ?? string.Empty;
        }

        if (job.Payload is not null)
        {
            SelectTag(PayloadKindComboBox, job.Payload.Kind);
            MessageTextBox.Text = job.Payload.Kind == "systemEvent"
                ? job.Payload.Text ?? string.Empty
                : job.Payload.Message ?? string.Empty;
        }

        SelectTag(SessionTargetComboBox, job.SessionTarget ?? "main");
        SelectTag(WakeModeComboBox, job.WakeMode ?? "next-heartbeat");
    }

    private static void SelectTag(ComboBox box, string tag)
    {
        foreach (var item in box.Items)
        {
            if (item is ComboBoxItem ci && (ci.Tag as string) == tag)
            {
                box.SelectedItem = item;
                return;
            }
        }
    }

    private static string? GetTag(ComboBox box)
    {
        return (box.SelectedItem as ComboBoxItem)?.Tag as string;
    }

    private void AddClicked(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void CancelClicked(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
