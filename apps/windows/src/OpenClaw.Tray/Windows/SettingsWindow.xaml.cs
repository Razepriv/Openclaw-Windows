using System.IO;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.Logging;
using OpenClaw.Core.Config;
using OpenClaw.Core.Voice;
using OpenClaw.Node.Voice;
using OpenClaw.Tray.Services;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// Editable settings surface for gateway + device + Voice Wake. Persists to
/// <c>~/.openclaw/openclaw.json</c> via <see cref="ConfigStore"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class SettingsWindow : Window
{
    private readonly ConfigStore _configStore;
    private readonly IAutoStartManager? _autoStartManager;
    private readonly ILogger<SettingsWindow> _logger;

    public SettingsWindow(
        ConfigStore configStore,
        ILogger<SettingsWindow> logger,
        IAutoStartManager? autoStartManager = null)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _autoStartManager = autoStartManager;
        InitializeComponent();
        PopulateStaticChoices();
        Loaded += (_, _) => LoadFromConfig();
        Closing += OnClosing;
    }

    private void PopulateStaticChoices()
    {
        foreach (var keyword in OpenWakeWordEngine.SupportedBuiltInKeywords)
        {
            WakeWordComboBox.Items.Add(keyword);
        }

        foreach (var chime in Enum.GetValues<VoiceWakeChime>())
        {
            TriggerChimeComboBox.Items.Add(chime);
            SendChimeComboBox.Items.Add(chime);
        }

        foreach (var device in MicDeviceEnumerator.Enumerate())
        {
            MicDeviceComboBox.Items.Add(device);
        }
    }

    private void LoadFromConfig()
    {
        try
        {
            var config = _configStore.Load();
            HostTextBox.Text = config.Gateway.Host;
            PortTextBox.Text = config.Gateway.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            TlsCheckBox.IsChecked = config.Gateway.Tls;
            TokenPasswordBox.Password = config.Gateway.Token ?? string.Empty;
            PasswordPasswordBox.Password = config.Gateway.Password ?? string.Empty;
            FingerprintsTextBox.Text = string.Join(Environment.NewLine, config.Gateway.TlsFingerprints);

            DisplayNameTextBox.Text = config.Node.DisplayName ?? Environment.MachineName;
            DeviceIdTextBox.Text = config.Node.DeviceId ?? "(will be generated on first connect)";

            CapSystemRun.IsChecked = config.Node.Capabilities.GetValueOrDefault("system.run", true);
            CapSystemNotify.IsChecked = config.Node.Capabilities.GetValueOrDefault("system.notify", true);
            CapClipboard.IsChecked = config.Node.Capabilities.GetValueOrDefault("clipboard", true);
            CapScreenSnap.IsChecked = config.Node.Capabilities.GetValueOrDefault("screen.snap", true);

            var voice = config.Node.Voice;
            VoiceEnabledCheckBox.IsChecked = voice.Enabled;
            PythonPathTextBox.Text = voice.PythonPath;
            WakeWordComboBox.SelectedItem = voice.TriggerWords.FirstOrDefault() ?? "jarvis";
            var micMatch = voice.MicDeviceId ?? MicDeviceEnumerator.DefaultDeviceId;
            foreach (var item in MicDeviceComboBox.Items)
            {
                if (item is MicDeviceInfo info && info.Id == micMatch)
                {
                    MicDeviceComboBox.SelectedItem = item;
                    break;
                }
            }
            if (MicDeviceComboBox.SelectedItem is null && MicDeviceComboBox.Items.Count > 0)
            {
                MicDeviceComboBox.SelectedIndex = 0;
            }

            VoiceLocaleTextBox.Text = voice.Locale;
            ThresholdSlider.Value = voice.DetectionThreshold;
            TriggerChimeComboBox.SelectedItem = voice.TriggerChime;
            SendChimeComboBox.SelectedItem = voice.SendChime;
            PttEnabledCheckBox.IsChecked = voice.PushToTalkEnabled;
            PttHotkeyTextBox.Text = voice.PushToTalkHotkey;

            // ---- Talk Mode (Phase 3) ----
            var talk = config.Node.TalkMode;
            TalkModeEnabledCheckBox.IsChecked = talk.Enabled;
            TalkVoiceIdTextBox.Text = talk.VoiceId ?? string.Empty;
            TalkModelIdTextBox.Text = talk.ModelId ?? string.Empty;
            TalkContinueCheckBox.IsChecked = talk.ContinueAfterReply;
            BargeInThresholdSlider.Value = talk.BargeInRmsThreshold;
            MaxTurnsTextBox.Text = talk.MaxTurnsPerSession.ToString(System.Globalization.CultureInfo.InvariantCulture);

            // ---- Updates (Phase 9) ----
            var update = config.Node.Update;
            UpdateEnabledCheckBox.IsChecked = update.Enabled;
            UpdateFeedUrlTextBox.Text = update.FeedUrl;
            foreach (var item in UpdateChannelComboBox.Items)
            {
                if (item is ComboBoxItem ci && (ci.Tag as string) == update.Channel)
                {
                    UpdateChannelComboBox.SelectedItem = item;
                    break;
                }
            }
            UpdateIntervalTextBox.Text = update.CheckIntervalHours.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            UpdateNotifyOnlyCheckBox.IsChecked = update.NotifyOnly;
            UpdateSkippedVersionTextBox.Text = update.SkippedVersion ?? string.Empty;

            // ---- Auto-start (Phase 11) ----
            if (_autoStartManager is not null)
            {
                AutoStartCheckBox.IsChecked = _autoStartManager.IsEnabled();
                AutoStartCheckBox.IsEnabled = true;
            }
            else
            {
                AutoStartCheckBox.IsEnabled = false;
            }

            // ---- Memory Vault (Phase 13) ----
            var vault = config.Node.MemoryVault;
            VaultEnabledCheckBox.IsChecked = vault.Enabled;
            VaultPathTextBox.Text = vault.VaultPath;
            VaultSyncIntervalTextBox.Text = vault.SyncIntervalMinutes.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load config for settings window");
            MessageBox.Show(this, $"Could not load config: {ex.Message}", "OpenClaw",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var config = _configStore.Load();
            config.Gateway.Host = HostTextBox.Text.Trim();
            config.Gateway.Port = int.TryParse(PortTextBox.Text, out var port) ? port : 18789;
            config.Gateway.Tls = TlsCheckBox.IsChecked == true;
            config.Gateway.Token = string.IsNullOrEmpty(TokenPasswordBox.Password) ? null : TokenPasswordBox.Password;
            config.Gateway.Password = string.IsNullOrEmpty(PasswordPasswordBox.Password) ? null : PasswordPasswordBox.Password;
            config.Gateway.TlsFingerprints = FingerprintsTextBox.Text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Core.Gateway.TlsFingerprint.Normalize)
                .Where(s => s.Length > 0)
                .ToList();

            config.Node.DisplayName = string.IsNullOrWhiteSpace(DisplayNameTextBox.Text)
                ? Environment.MachineName
                : DisplayNameTextBox.Text.Trim();

            config.Node.Capabilities["system.run"] = CapSystemRun.IsChecked == true;
            config.Node.Capabilities["system.notify"] = CapSystemNotify.IsChecked == true;
            config.Node.Capabilities["clipboard"] = CapClipboard.IsChecked == true;
            config.Node.Capabilities["screen.snap"] = CapScreenSnap.IsChecked == true;

            config.Node.Voice.Enabled = VoiceEnabledCheckBox.IsChecked == true;
            config.Node.Voice.PythonPath = string.IsNullOrWhiteSpace(PythonPathTextBox.Text)
                ? "python"
                : PythonPathTextBox.Text.Trim();
            var wake = WakeWordComboBox.SelectedItem as string ?? "jarvis";
            config.Node.Voice.TriggerWords = new List<string> { wake };
            if (MicDeviceComboBox.SelectedItem is MicDeviceInfo picked)
            {
                config.Node.Voice.MicDeviceId = picked.Id == MicDeviceEnumerator.DefaultDeviceId ? null : picked.Id;
            }
            config.Node.Voice.Locale = string.IsNullOrWhiteSpace(VoiceLocaleTextBox.Text)
                ? "en-US"
                : VoiceLocaleTextBox.Text.Trim();
            config.Node.Voice.DetectionThreshold = ThresholdSlider.Value;
            config.Node.Voice.TriggerChime = (VoiceWakeChime)(TriggerChimeComboBox.SelectedItem ?? VoiceWakeChime.Subtle);
            config.Node.Voice.SendChime = (VoiceWakeChime)(SendChimeComboBox.SelectedItem ?? VoiceWakeChime.None);
            config.Node.Voice.PushToTalkEnabled = PttEnabledCheckBox.IsChecked == true;
            config.Node.Voice.PushToTalkHotkey = string.IsNullOrWhiteSpace(PttHotkeyTextBox.Text)
                ? "RAlt"
                : PttHotkeyTextBox.Text.Trim();
            config.Node.Voice.Normalize();

            // ---- Talk Mode (Phase 3) ----
            config.Node.TalkMode.Enabled = TalkModeEnabledCheckBox.IsChecked == true;
            config.Node.TalkMode.VoiceId = string.IsNullOrWhiteSpace(TalkVoiceIdTextBox.Text)
                ? null
                : TalkVoiceIdTextBox.Text.Trim();
            config.Node.TalkMode.ModelId = string.IsNullOrWhiteSpace(TalkModelIdTextBox.Text)
                ? null
                : TalkModelIdTextBox.Text.Trim();
            config.Node.TalkMode.ContinueAfterReply = TalkContinueCheckBox.IsChecked == true;
            config.Node.TalkMode.BargeInRmsThreshold = BargeInThresholdSlider.Value;
            if (int.TryParse(
                    MaxTurnsTextBox.Text,
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var maxTurns))
            {
                config.Node.TalkMode.MaxTurnsPerSession = maxTurns;
            }
            config.Node.TalkMode.Normalize();

            // ---- Updates (Phase 9) ----
            config.Node.Update.Enabled = UpdateEnabledCheckBox.IsChecked == true;
            config.Node.Update.FeedUrl = string.IsNullOrWhiteSpace(UpdateFeedUrlTextBox.Text)
                ? "https://openclaw.ai/appcast-windows.xml"
                : UpdateFeedUrlTextBox.Text.Trim();
            if (UpdateChannelComboBox.SelectedItem is ComboBoxItem selectedChannel
                && selectedChannel.Tag is string channelTag)
            {
                config.Node.Update.Channel = channelTag;
            }
            if (double.TryParse(
                    UpdateIntervalTextBox.Text,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var interval))
            {
                config.Node.Update.CheckIntervalHours = interval;
            }
            config.Node.Update.NotifyOnly = UpdateNotifyOnlyCheckBox.IsChecked == true;
            config.Node.Update.SkippedVersion = string.IsNullOrWhiteSpace(UpdateSkippedVersionTextBox.Text)
                ? null
                : UpdateSkippedVersionTextBox.Text.Trim();
            config.Node.Update.Normalize();

            // ---- Memory Vault (Phase 13) ----
            config.Node.MemoryVault.Enabled = VaultEnabledCheckBox.IsChecked == true;
            config.Node.MemoryVault.VaultPath = string.IsNullOrWhiteSpace(VaultPathTextBox.Text)
                ? OpenClaw.Core.Memory.MemoryVaultConfig.DefaultVaultPath()
                : VaultPathTextBox.Text.Trim();
            if (double.TryParse(
                    VaultSyncIntervalTextBox.Text,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var syncInterval))
            {
                config.Node.MemoryVault.SyncIntervalMinutes = syncInterval;
            }
            config.Node.MemoryVault.Normalize();

            _configStore.Save(config);

            // ---- Auto-start (Phase 11) ----
            if (_autoStartManager is not null)
            {
                try
                {
                    if (AutoStartCheckBox.IsChecked == true)
                    {
                        _autoStartManager.Enable();
                    }
                    else
                    {
                        _autoStartManager.Disable();
                    }
                }
                catch (Exception autostartEx)
                {
                    _logger.LogWarning(autostartEx, "Failed to update auto-start registration");
                }
            }

            Hide();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save config");
            MessageBox.Show(this, $"Could not save settings: {ex.Message}", "OpenClaw",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ---- Phase 13: Memory Vault browse ----------------------------------------

    private void BrowseVaultPathClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select the Obsidian vault folder",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };
        if (!string.IsNullOrWhiteSpace(VaultPathTextBox.Text) && Directory.Exists(VaultPathTextBox.Text))
        {
            dialog.InitialDirectory = VaultPathTextBox.Text;
        }
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            VaultPathTextBox.Text = dialog.SelectedPath;
        }
    }

    // ---- Phase 12: A3 custom wake word browse + A6 Python validation ------

    private void BrowseWakeWordClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select a custom OpenWakeWord .onnx model",
            Filter = "ONNX model files (*.onnx)|*.onnx|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == true)
        {
            CustomWakeWordPathTextBox.Text = dialog.FileName;
        }
    }

    private async void TestPythonClicked(object sender, RoutedEventArgs e)
    {
        var pythonPath = string.IsNullOrWhiteSpace(PythonPathTextBox.Text) ? "python" : PythonPathTextBox.Text.Trim();
        PythonTestResultText.Text = "Testing...";
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = pythonPath,
                ArgumentList = { "-c", "import openwakeword; print('OK', openwakeword.__version__)" },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc is null)
            {
                PythonTestResultText.Text = "FAIL: could not start Python process";
                return;
            }
            var stdout = await proc.StandardOutput.ReadToEndAsync().ConfigureAwait(true);
            var stderr = await proc.StandardError.ReadToEndAsync().ConfigureAwait(true);
            await proc.WaitForExitAsync().ConfigureAwait(true);
            if (proc.ExitCode == 0 && stdout.StartsWith("OK"))
            {
                PythonTestResultText.Text = $"OK: openwakeword {stdout.Trim().Replace("OK ", "")}";
                PythonTestResultText.Foreground = (System.Windows.Media.Brush)FindResource("GoodAccent");
            }
            else
            {
                var msg = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : $"exit code {proc.ExitCode}";
                PythonTestResultText.Text = $"FAIL: {msg}";
                PythonTestResultText.Foreground = (System.Windows.Media.Brush)FindResource("DangerAccent");
            }
        }
        catch (Exception ex)
        {
            PythonTestResultText.Text = $"FAIL: {ex.Message}";
            PythonTestResultText.Foreground = (System.Windows.Media.Brush)FindResource("DangerAccent");
        }
    }

    private void CancelClicked(object sender, RoutedEventArgs e) => Hide();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
