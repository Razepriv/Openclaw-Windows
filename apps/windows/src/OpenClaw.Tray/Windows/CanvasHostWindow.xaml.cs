using System.IO;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using OpenClaw.Core.Canvas;
using OpenClaw.Core.Config;

namespace OpenClaw.Tray.Windows;

/// <summary>
/// WebView2-hosted Canvas window. Implements <see cref="ICanvasHost"/> so the
/// Phase 4 Node canvas handlers can push content from the gateway side.
/// All operations marshal onto the WPF dispatcher before touching the
/// WebView2 control.
/// </summary>
[SupportedOSPlatform("windows")]
public partial class CanvasHostWindow : Window, ICanvasHost
{
    private readonly ConfigStore _configStore;
    private readonly ILogger<CanvasHostWindow> _logger;
    private readonly TaskCompletionSource _initializedTcs =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _webViewReady;

    public CanvasHostWindow(ConfigStore configStore, ILogger<CanvasHostWindow> logger)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        InitializeComponent();
        var canvasConfig = LoadCanvasConfig();
        Width = canvasConfig.Width;
        Height = canvasConfig.Height;
        Topmost = canvasConfig.Topmost;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private CanvasConfig LoadCanvasConfig()
    {
        try
        {
            return _configStore.Load().Node.Canvas;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load canvas config — using defaults");
            return new CanvasConfig();
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var userDataFolder = Path.Combine(ConfigStore.DefaultDirectory, "CanvasWebView2");
            Directory.CreateDirectory(userDataFolder);
            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder).ConfigureAwait(true);
            await WebView.EnsureCoreWebView2Async(env).ConfigureAwait(true);
            _webViewReady = true;
            _initializedTcs.TrySetResult();
            _logger.LogInformation("Canvas WebView2 ready");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Canvas WebView2 initialization failed");
            _initializedTcs.TrySetException(ex);
            UrlLabel.Text = $"WebView2 failed: {ex.Message}";
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Keep the window alive so the agent can re-show without re-initializing
        // the WebView2 environment.
        e.Cancel = true;
        Hide();
    }

    public new bool IsVisible
    {
        get
        {
            if (Dispatcher.CheckAccess()) return base.IsVisible;
            return Dispatcher.Invoke(() => base.IsVisible);
        }
    }

    public async Task PresentAsync(Uri? url, CancellationToken cancellationToken)
    {
        await EnsureOnUiThreadAsync(cancellationToken).ConfigureAwait(false);
        await EnsureWebViewInitializedAsync(cancellationToken).ConfigureAwait(false);

        await Dispatcher.InvokeAsync(() =>
        {
            if (!base.IsVisible)
            {
                Show();
            }
            Activate();
            if (url is not null)
            {
                UrlLabel.Text = url.ToString();
                WebView.CoreWebView2?.Navigate(url.ToString());
            }
        }).Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task HideAsync(CancellationToken cancellationToken)
    {
        return Dispatcher.InvokeAsync(() =>
        {
            if (base.IsVisible) Hide();
        }).Task.WaitAsync(cancellationToken);
    }

    public async Task NavigateAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        await EnsureWebViewInitializedAsync(cancellationToken).ConfigureAwait(false);
        await Dispatcher.InvokeAsync(() =>
        {
            UrlLabel.Text = url.ToString();
            WebView.CoreWebView2?.Navigate(url.ToString());
        }).Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> EvalAsync(string script, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(script);
        await EnsureWebViewInitializedAsync(cancellationToken).ConfigureAwait(false);
        var result = await Dispatcher.InvokeAsync(async () =>
        {
            var core = WebView.CoreWebView2;
            if (core is null) return string.Empty;
            return await core.ExecuteScriptAsync(script).ConfigureAwait(true);
        }).Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return await result.ConfigureAwait(false);
    }

    public async Task<byte[]> SnapshotAsync(CancellationToken cancellationToken)
    {
        await EnsureWebViewInitializedAsync(cancellationToken).ConfigureAwait(false);
        var bytes = await Dispatcher.InvokeAsync(() => RenderWebViewToPng()).Task
            .WaitAsync(cancellationToken).ConfigureAwait(false);
        return bytes;
    }

    private byte[] RenderWebViewToPng()
    {
        // Render the WebView2 + surrounding chrome via RenderTargetBitmap. WebView2
        // draws via Composition so RenderTargetBitmap may produce a blank area for
        // the Chromium surface on some GPU drivers; for those cases the gateway can
        // still read the evaluated DOM via canvas.eval as a fallback.
        int width = Math.Max(1, (int)Math.Ceiling(WebView.ActualWidth));
        int height = Math.Max(1, (int)Math.Ceiling(WebView.ActualHeight));
        var dpi = VisualTreeHelper.GetDpi(WebView);
        var bitmap = new RenderTargetBitmap(
            (int)(width * dpi.DpiScaleX),
            (int)(height * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        bitmap.Render(WebView);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private async Task EnsureWebViewInitializedAsync(CancellationToken cancellationToken)
    {
        if (_webViewReady) return;
        await EnsureOnUiThreadAsync(cancellationToken).ConfigureAwait(false);
        await _initializedTcs.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private Task EnsureOnUiThreadAsync(CancellationToken cancellationToken)
    {
        // If we're not yet loaded, Show() from a background thread to force Loaded to fire.
        if (Dispatcher.CheckAccess())
        {
            if (!IsLoaded)
            {
                // Force the window to exist so Loaded fires.
                try { Show(); Hide(); } catch { }
            }
            return Task.CompletedTask;
        }

        return Dispatcher.InvokeAsync(() =>
        {
            if (!IsLoaded)
            {
                try { Show(); Hide(); } catch { }
            }
        }).Task.WaitAsync(cancellationToken);
    }

    private void ReloadClicked(object sender, RoutedEventArgs e)
    {
        WebView.CoreWebView2?.Reload();
    }

    private void HideClicked(object sender, RoutedEventArgs e)
    {
        Hide();
    }
}
