using System;

using NUnit.Framework;

using Rpa.Orchestrator.Core.Scheduling;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class ScheduleEvaluatorTests
{
    private static readonly DateTimeOffset Tuesday = new DateTimeOffset(2026, 1, 6, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Interval_ReturnsFromPlusNMinutes()
    {
        var trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 15 };

        DateTimeOffset? next = ScheduleEvaluator.GetNextRunAt(trigger, Tuesday);

        Assert.That(next, Is.EqualTo(Tuesday.AddMinutes(15)));
    }

    [Test]
    public void Daily_BeforeTime_ReturnsTodayAtTime()
    {
        var trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Daily, Hour = 18, Minute = 30 };

        DateTimeOffset? next = ScheduleEvaluator.GetNextRunAt(trigger, Tuesday);

        Assert.That(next, Is.EqualTo(new DateTimeOffset(2026, 1, 6, 18, 30, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Daily_AfterTime_ReturnsTomorrowAtTime()
    {
        var trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Daily, Hour = 9, Minute = 0 };

        DateTimeOffset? next = ScheduleEvaluator.GetNextRunAt(trigger, Tuesday);

        Assert.That(next, Is.EqualTo(new DateTimeOffset(2026, 1, 7, 9, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Weekly_ReturnsNearestConfiguredDay()
    {
        // 06.01.2026 — вторник. Ближайшая пятница — 09.01.2026.
        var trigger = new ScheduleTrigger
        {
            Kind = ScheduleTriggerKind.Weekly,
            Hour = 10,
            Minute = 15,
            DaysOfWeek = new[] { DayOfWeek.Friday }
        };

        DateTimeOffset? next = ScheduleEvaluator.GetNextRunAt(trigger, Tuesday);

        Assert.That(next, Is.EqualTo(new DateTimeOffset(2026, 1, 9, 10, 15, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Cron_EveryHour_ReturnsNextHour()
    {
        var trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Cron, Cron = "0 * * * *" };

        DateTimeOffset? next = ScheduleEvaluator.GetNextRunAt(trigger, Tuesday);

        Assert.That(next, Is.EqualTo(new DateTimeOffset(2026, 1, 6, 13, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Cron_Invalid_ReturnsNullAndError()
    {
        var trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Cron, Cron = "not a cron" };

        Assert.Multiple(() =>
        {
            Assert.That(ScheduleEvaluator.TryValidate(trigger, out string error), Is.False);
            Assert.That(error, Is.Not.Empty);
            Assert.That(ScheduleEvaluator.GetNextRunAt(trigger, Tuesday), Is.Null);
        });
    }

    [Test]
    public void Validate_IntervalZero_ReturnsError()
    {
        var trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 0 };

        Assert.Multiple(() =>
        {
            Assert.That(ScheduleEvaluator.TryValidate(trigger, out string error), Is.False);
            Assert.That(error, Does.Contain("интервал"));
        });
    }
}