using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Phase5;

public sealed class ChannelsMessagesTests
{
    [Fact]
    public void ChannelsCommands_AreCanonicalStrings()
    {
        ChannelsCommands.Status.Should().Be("channels.status");
        ChannelsCommands.Logout.Should().Be("channels.logout");
    }

    [Fact]
    public void ChannelsCommands_All_HasTwo()
    {
        ChannelsCommands.All.Should().HaveCount(2);
    }

    [Fact]
    public void ChannelsStatusSnapshot_Failure_Factory()
    {
        var snap = ChannelsStatusSnapshot.Failure("TRANSPORT", "boom");
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("TRANSPORT");
        snap.ErrorMessage.Should().Be("boom");
        snap.Channels.Should().BeEmpty();
    }

    [Fact]
    public void ChannelsLogoutResult_Failure_Factory()
    {
        var result = ChannelsLogoutResult.Failure("NOPE", "cannot log out");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("NOPE");
        result.ErrorMessage.Should().Be("cannot log out");
    }

    [Fact]
    public void ChannelAccountSnapshot_PopulatesExpectedFields()
    {
        var account = new ChannelAccountSnapshot
        {
            AccountId = "slack-primary",
            Name = "OpenClaw Workspace",
            Enabled = true,
            Connected = true,
            HealthState = "ok",
            Mode = "bot",
        };
        account.AccountId.Should().Be("slack-primary");
        account.Enabled.Should().BeTrue();
        account.Connected.Should().BeTrue();
        account.HealthState.Should().Be("ok");
    }

    [Fact]
    public void ChannelSummary_AcceptsEmptyAccounts()
    {
        var summary = new ChannelSummary
        {
            ChannelId = "telegram",
            Label = "Telegram",
            Accounts = Array.Empty<ChannelAccountSnapshot>(),
        };
        summary.Accounts.Should().BeEmpty();
        summary.Label.Should().Be("Telegram");
    }
}
