namespace OpenClaw.Core.Gateway;

/// <summary>
/// Exponential backoff reconnect policy with jitter.
/// Starts at <see cref="InitialDelay"/>, doubles up to <see cref="MaxDelay"/>,
/// then stays at the cap. A random ±25% jitter is applied each attempt.
/// </summary>
public sealed class ReconnectPolicy
{
    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromSeconds(30);
    public double JitterFactor { get; init; } = 0.25;

    private int _attempt;
    private readonly Random _random = Random.Shared;

    /// <summary>
    /// Reset the attempt counter. Call this after a successful handshake.
    /// </summary>
    public void Reset() => Interlocked.Exchange(ref _attempt, 0);

    /// <summary>
    /// Returns the delay for the next reconnect attempt and increments the internal counter.
    /// </summary>
    public TimeSpan NextDelay()
    {
        var attempt = Interlocked.Increment(ref _attempt);
        // 2^(attempt-1) — shift on a long to avoid overflow when attempt > 30.
        double multiplier = attempt <= 30 ? (1L << (attempt - 1)) : double.MaxValue;
        var base_ = InitialDelay.TotalMilliseconds * multiplier;
        if (double.IsInfinity(base_) || base_ > MaxDelay.TotalMilliseconds)
        {
            base_ = MaxDelay.TotalMilliseconds;
        }

        var jitterRange = base_ * JitterFactor;
        var jitter = (_random.NextDouble() * 2.0 - 1.0) * jitterRange;
        var total = Math.Max(0, base_ + jitter);
        return TimeSpan.FromMilliseconds(total);
    }

    /// <summary>Current attempt count. Zero after <see cref="Reset"/>.</summary>
    public int AttemptCount => Volatile.Read(ref _attempt);
}
