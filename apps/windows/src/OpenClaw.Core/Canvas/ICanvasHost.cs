namespace OpenClaw.Core.Canvas;

/// <summary>
/// Abstraction over the WebView2-backed Canvas window. The Windows Phase 4
/// implementation lives in the Tray project and marshals every call onto
/// the WPF dispatcher; the Node command handlers depend only on this
/// interface so they stay testable.
/// </summary>
public interface ICanvasHost
{
    /// <summary>
    /// Show the Canvas window (creates it if necessary) and optionally
    /// navigate to <paramref name="url"/>.
    /// </summary>
    Task PresentAsync(Uri? url, CancellationToken cancellationToken);

    /// <summary>Hide the Canvas window without destroying its state.</summary>
    Task HideAsync(CancellationToken cancellationToken);

    /// <summary>Navigate the embedded WebView2 to <paramref name="url"/>.</summary>
    Task NavigateAsync(Uri url, CancellationToken cancellationToken);

    /// <summary>
    /// Run a JavaScript snippet inside the embedded WebView2 and return the
    /// result as a JSON-serialized string (WebView2's native behavior).
    /// </summary>
    Task<string> EvalAsync(string script, CancellationToken cancellationToken);

    /// <summary>
    /// Capture a PNG screenshot of the current Canvas content. Returns the
    /// raw PNG bytes.
    /// </summary>
    Task<byte[]> SnapshotAsync(CancellationToken cancellationToken);

    /// <summary>True while the Canvas window is currently shown on-screen.</summary>
    bool IsVisible { get; }
}
