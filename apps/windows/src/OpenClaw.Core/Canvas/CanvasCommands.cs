namespace OpenClaw.Core.Canvas;

/// <summary>
/// Canonical OpenClaw Canvas command names. Mirrors
/// <c>apps/shared/OpenClawKit/Sources/OpenClawKit/CanvasCommands.swift</c>.
/// The gateway invokes these via <c>node.invoke</c> against a node that
/// advertises Canvas capability.
/// </summary>
public static class CanvasCommands
{
    /// <summary>Show the Canvas window and optionally navigate to a URL.</summary>
    public const string Present = "canvas.present";

    /// <summary>Hide the Canvas window (window stays alive, content preserved).</summary>
    public const string Hide = "canvas.hide";

    /// <summary>Navigate the Canvas WebView to a new URL.</summary>
    public const string Navigate = "canvas.navigate";

    /// <summary>Run a JavaScript snippet inside the Canvas WebView and return its result.</summary>
    public const string Eval = "canvas.eval";

    /// <summary>Capture a PNG screenshot of the current Canvas content.</summary>
    public const string Snapshot = "canvas.snapshot";

    /// <summary>Every command name, ordered for capability advertising.</summary>
    public static readonly IReadOnlyList<string> All = new[]
    {
        Present, Hide, Navigate, Eval, Snapshot,
    };
}
