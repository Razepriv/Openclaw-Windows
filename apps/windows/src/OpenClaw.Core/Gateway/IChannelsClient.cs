namespace OpenClaw.Core.Gateway;

/// <summary>
/// Transport-agnostic contract for the <c>channels.*</c> RPCs. Phase 5's
/// Settings → Channels tab depends on this interface.
/// </summary>
public interface IChannelsClient
{
    Task<ChannelsStatusSnapshot> GetStatusAsync(bool probe = false, CancellationToken cancellationToken = default);

    Task<ChannelsLogoutResult> LogoutAsync(string channel, string? accountId = null, CancellationToken cancellationToken = default);
}
