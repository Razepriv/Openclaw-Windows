using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using OpenClaw.Core.Voice;

namespace OpenClaw.Tray.Voice;

// Also used by the Phase 3 Talk Mode service via ApplyTalkModeEvent.

/// <summary>
/// Frameless, topmost, click-through overlay window anchored to the bottom
/// center of the primary screen. Displays the active Voice Wake state and
/// live partial transcripts during a capture session.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class VoiceWakeOverlayWindow : Window
{
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int GWL_EXSTYLE = -20;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    public VoiceWakeOverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // Make the window fully click-through so keyboard/mouse don't steal focus.
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + ((workArea.Width - ActualWidth) / 2);
        Top = workArea.Bottom - ActualHeight - 80;
    }

    public void ApplySessionEvent(VoiceWakeSessionEvent evt)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ApplySessionEvent(evt), DispatcherPriority.Background);
            return;
        }

        switch (evt.Kind)
        {
            case VoiceWakeSessionEventKind.WakeTriggered:
            case VoiceWakeSessionEventKind.PushToTalkStarted:
                StateLabel.Text = "Listening...";
                TranscriptLabel.Text = string.Empty;
                ShowWithFade();
                break;

            case VoiceWakeSessionEventKind.PartialTranscript:
                StateLabel.Text = "Listening...";
                TranscriptLabel.Text = evt.Text ?? string.Empty;
                break;

            case VoiceWakeSessionEventKind.FinalTranscript:
                StateLabel.Text = "Sending...";
                TranscriptLabel.Text = evt.Text ?? string.Empty;
                break;

            case VoiceWakeSessionEventKind.SendAcknowledged:
                StateLabel.Text = "Sent";
                HideWithFade();
                break;

            case VoiceWakeSessionEventKind.SendFailed:
                StateLabel.Text = "Failed";
                TranscriptLabel.Text = evt.Text ?? "send failed";
                HideWithFade();
                break;

            case VoiceWakeSessionEventKind.Empty:
            case VoiceWakeSessionEventKind.Cancelled:
            case VoiceWakeSessionEventKind.ReturnedToIdle:
                HideWithFade();
                break;
        }
    }

    /// <summary>
    /// Apply a Phase 3 Talk Mode session event to the overlay. Handles the
    /// full multi-turn conversation life cycle including the Speaking state
    /// and streaming reply deltas.
    /// </summary>
    public void ApplyTalkModeEvent(TalkModeSessionEvent evt)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ApplyTalkModeEvent(evt), DispatcherPriority.Background);
            return;
        }

        switch (evt.Kind)
        {
            case TalkModeSessionEventKind.WakeTriggered:
            case TalkModeSessionEventKind.PushToTalkStarted:
            case TalkModeSessionEventKind.CaptureStarted:
                StateLabel.Text = "Listening...";
                TranscriptLabel.Text = string.Empty;
                ShowWithFade();
                break;

            case TalkModeSessionEventKind.PartialTranscript:
                StateLabel.Text = "Listening...";
                TranscriptLabel.Text = evt.Text ?? string.Empty;
                break;

            case TalkModeSessionEventKind.FinalTranscript:
                StateLabel.Text = "You said";
                TranscriptLabel.Text = evt.Text ?? string.Empty;
                break;

            case TalkModeSessionEventKind.ThinkingStarted:
                StateLabel.Text = "Thinking...";
                break;

            case TalkModeSessionEventKind.ReplyDelta:
                StateLabel.Text = "Replying...";
                TranscriptLabel.Text = evt.Text ?? string.Empty;
                break;

            case TalkModeSessionEventKind.ReplyFinal:
                StateLabel.Text = "Speaking...";
                TranscriptLabel.Text = evt.Text ?? string.Empty;
                break;

            case TalkModeSessionEventKind.SpeakingStarted:
                StateLabel.Text = "Speaking...";
                break;

            case TalkModeSessionEventKind.PlaybackCompleted:
                // Don't hide yet if multi-turn — the session machine will transition to Listening.
                break;

            case TalkModeSessionEventKind.BargeInTriggered:
                StateLabel.Text = "Listening...";
                TranscriptLabel.Text = string.Empty;
                break;

            case TalkModeSessionEventKind.ReturnedToListening:
                StateLabel.Text = "Listening for follow-up...";
                TranscriptLabel.Text = string.Empty;
                break;

            case TalkModeSessionEventKind.Error:
                StateLabel.Text = "Error";
                TranscriptLabel.Text = evt.Text ?? "see tray log";
                HideWithFade();
                break;

            case TalkModeSessionEventKind.ConversationEnded:
            case TalkModeSessionEventKind.Empty:
            case TalkModeSessionEventKind.Cancelled:
            case TalkModeSessionEventKind.Dismissed:
            case TalkModeSessionEventKind.ReturnedToIdle:
                HideWithFade();
                break;
        }
    }

    public void UpdateLevel(double level)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateLevel(level), DispatcherPriority.Background);
            return;
        }
        Orb.Level = Math.Clamp(level, 0.0, 1.0);
    }

    private void ShowWithFade()
    {
        if (!IsVisible) Show();
        Opacity = 1.0;
    }

    private void HideWithFade()
    {
        Opacity = 0.0;
        Hide();
    }
}
