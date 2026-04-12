using FluentAssertions;
using OpenClaw.Core.Gateway;

namespace OpenClaw.Windows.Tests.Phase5;

public sealed class CronMessagesTests
{
    [Fact]
    public void CronCommands_AreCanonicalStrings()
    {
        CronCommands.List.Should().Be("cron.list");
        CronCommands.Status.Should().Be("cron.status");
        CronCommands.Add.Should().Be("cron.add");
        CronCommands.Update.Should().Be("cron.update");
        CronCommands.Remove.Should().Be("cron.remove");
        CronCommands.Run.Should().Be("cron.run");
        CronCommands.Runs.Should().Be("cron.runs");
    }

    [Fact]
    public void CronCommands_All_ContainsExpectedMethods()
    {
        CronCommands.All.Should().HaveCount(7);
        CronCommands.All.Should().Contain(new[]
        {
            CronCommands.List, CronCommands.Status, CronCommands.Add,
            CronCommands.Update, CronCommands.Remove, CronCommands.Run, CronCommands.Runs,
        });
    }

    [Fact]
    public void CronSchedule_CreateEvery_PopulatesFields()
    {
        var schedule = CronSchedule.CreateEvery(everyMs: 60_000);
        schedule.Kind.Should().Be("every");
        schedule.EveryMs.Should().Be(60_000);
        schedule.AnchorMs.Should().BeNull();
        schedule.At.Should().BeNull();
        schedule.Expression.Should().BeNull();
    }

    [Fact]
    public void CronSchedule_CreateEvery_WithAnchor_PopulatesAnchor()
    {
        var schedule = CronSchedule.CreateEvery(3_600_000, anchorMs: 123);
        schedule.EveryMs.Should().Be(3_600_000);
        schedule.AnchorMs.Should().Be(123);
    }

    [Fact]
    public void CronSchedule_CreateAt_PopulatesAt()
    {
        var schedule = CronSchedule.CreateAt("2026-12-31T23:59:00Z");
        schedule.Kind.Should().Be("at");
        schedule.At.Should().Be("2026-12-31T23:59:00Z");
    }

    [Fact]
    public void CronSchedule_CreateExpression_PopulatesCron()
    {
        var schedule = CronSchedule.CreateExpression("0 9 * * *", "America/Los_Angeles");
        schedule.Kind.Should().Be("cron");
        schedule.Expression.Should().Be("0 9 * * *");
        schedule.Timezone.Should().Be("America/Los_Angeles");
    }

    [Fact]
    public void CronPayload_SystemEvent_PopulatesText()
    {
        var payload = CronPayload.SystemEvent("wake up");
        payload.Kind.Should().Be("systemEvent");
        payload.Text.Should().Be("wake up");
        payload.Message.Should().BeNull();
    }

    [Fact]
    public void CronPayload_AgentTurn_PopulatesMessage()
    {
        var payload = CronPayload.AgentTurn("summarize my emails");
        payload.Kind.Should().Be("agentTurn");
        payload.Message.Should().Be("summarize my emails");
        payload.Text.Should().BeNull();
    }

    [Fact]
    public void CronListResult_Failure_Factory()
    {
        var result = CronListResult.Failure("TRANSPORT", "boom");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("TRANSPORT");
        result.ErrorMessage.Should().Be("boom");
        result.Jobs.Should().BeEmpty();
    }

    [Fact]
    public void CronOperationResult_Failure_Factory()
    {
        var result = CronOperationResult.Failure("NOPE", "nope");
        result.Ok.Should().BeFalse();
        result.ErrorCode.Should().Be("NOPE");
        result.ErrorMessage.Should().Be("nope");
        result.JobId.Should().BeNull();
        result.Job.Should().BeNull();
    }

    [Fact]
    public void CronJobCreate_Defaults_AreSensible()
    {
        var create = new CronJobCreate
        {
            Name = "daily summary",
            Schedule = CronSchedule.CreateEvery(86_400_000),
            Payload = CronPayload.AgentTurn("what's new today?"),
        };
        create.Enabled.Should().BeTrue();
        create.SessionTarget.Should().Be("main");
        create.WakeMode.Should().Be("next-heartbeat");
    }
}
