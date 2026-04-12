using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Threading;
using OpenClaw.Node.Handlers;

namespace OpenClaw.Tray.Services;

/// <summary>
/// WPF-backed <see cref="IClipboardService"/> that marshals clipboard access
/// onto the STA UI thread via <see cref="Dispatcher"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WpfClipboardService : IClipboardService
{
    public Task<string> GetTextAsync(CancellationToken cancellationToken)
    {
        var dispatcher = Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("WPF Application not initialized");
        return dispatcher.InvokeAsync(() => Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty)
            .Task
            .WaitAsync(cancellationToken);
    }

    public Task SetTextAsync(string text, CancellationToken cancellationToken)
    {
        var dispatcher = Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("WPF Application not initialized");
        return dispatcher.InvokeAsync(() =>
        {
            if (string.IsNullOrEmpty(text))
            {
                Clipboard.Clear();
            }
            else
            {
                Clipboard.SetText(text);
            }
        }).Task.WaitAsync(cancellationToken);
    }
}
