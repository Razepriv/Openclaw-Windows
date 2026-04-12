using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Phase5;

public sealed class SessionsMessagesTests
{
    [Fact]
    public void SessionsCommands_AreCanonicalStrings()
    {
        SessionsCommands.List.Should().Be("sessions.list");
        SessionsCommands.Preview.Should().Be("sessions.preview");
        SessionsCommands.Subscribe.Should().Be("sessions.subscribe");
        SessionsCommands.Unsubscribe.Should().Be("sessions.unsubscribe");
        SessionsCommands.Usage.Should().Be("sessions.usage");
    }

    [Fact]
    public void SessionsCommands_All_HasFiveMethods()
    {
        SessionsCommands.All.Should().HaveCount(5);
        SessionsCommands.All.Should().Contain(SessionsCommands.List);
        SessionsCommands.All.Should().Contain(SessionsCommands.Preview);
        SessionsCommands.All.Should().Contain(SessionsCommands.Subscribe);
        SessionsCommands.All.Should().Contain(SessionsCommands.Unsubscribe);
        SessionsCommands.All.Should().Contain(SessionsCommands.Usage);
    }

    [Fact]
    public void SessionsListResult_Failure_Factory()
    {
        var result = SessionsListResult.Failure("TRANSPORT", "oops");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
        result.ErrorMessage.Should().Be("oops");
        result.Sessions.Should().BeEmpty();
    }

    [Fact]
    public void SessionsPreviewResult_Failure_Factory()
    {
        var result = SessionsPreviewResult.Failure("BAD", "no");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("BAD");
        result.Previews.Should().BeEmpty();
    }

    [Fact]
    public void SessionsUsageSnapshot_Failure_Factory()
    {
        var snap = SessionsUsageSnapshot.Failure("BUDGET", "unavailable");
        snap.Ok.Should().BeFalse();
        snap.ErrorCode.Should().Be("BUDGET");
        snap.SessionCount.Should().Be(0);
        snap.TotalCost.Should().BeNull();
    }

    [Fact]
    public void SessionsChangedEvent_EventName_IsCanonical()
    {
        SessionsChangedEvent.EventName.Should().Be("sessions.changed");
    }

    [Fact]
    public void SessionSummary_RequiresKey()
    {
        var summary = new SessionSummary { Key = "main" };
        summary.Key.Should().Be("main");
        summary.AgentId.Should().BeNull();
    }

    [Fact]
    public void SessionPreview_DefaultsAreEmpty()
    {
        var preview = new SessionPreview
        {
            Key = "main",
            Items = Array.Empty<SessionPreviewItem>(),
        };
        preview.Items.Should().BeEmpty();
        preview.Status.Should().BeNull();
    }
}
