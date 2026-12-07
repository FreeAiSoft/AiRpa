using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using NUnit.Framework;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Scheduling;
using Rpa.Orchestrator.Core.Services;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class SchedulerServiceTests
{
    [Test]
    public async Task DueSchedule_EnqueuesAndRecalculatesNextRunAt()
    {
        var now = new DateTimeOffset(2026, 1, 6, 12, 0, 0, TimeSpan.Zero);
        var schedule = new Schedule
        {
            Id = "s1",
            RobotId = "r1",
            Name = "Every hour",
            Enabled = true,
            Trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 60 },
            NextRunAt = now
        };

        var schedules = new List<Schedule> { schedule };
        var queue = new RunQueue();

        var service = new SchedulerService(() => schedules, queue, TimeSpan.FromMilliseconds(50), () => now);

        service.Start();
        await WaitUntilAsync(() => queue.Count > 0);
        service.Stop();

        Assert.Multiple(() =>
        {
            Assert.That(queue.Count, Is.EqualTo(1));
            Assert.That(queue.TryDequeue(out QueueItem item), Is.True);
            Assert.That(item.RobotId, Is.EqualTo("r1"));
            Assert.That(item.Trigger, Is.EqualTo(RunTrigger.Schedule));
            Assert.That(schedule.NextRunAt, Is.EqualTo(now.AddMinutes(60)));
        });
    }

    [Test]
    public async Task DisabledSchedule_DoesNotFire()
    {
        var now = new DateTimeOffset(2026, 1, 6, 12, 0, 0, TimeSpan.Zero);
        var schedule = new Schedule
        {
            Id = "s1",
            RobotId = "r1",
            Name = "Disabled",
            Enabled = false,
            Trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 60 },
            NextRunAt = now
        };

        var schedules = new List<Schedule> { schedule };
        var queue = new RunQueue();

        var service = new SchedulerService(() => schedules, queue, TimeSpan.FromMilliseconds(50), () => now);

        service.Start();
        await Task.Delay(150);
        service.Stop();

        Assert.That(queue.Count, Is.EqualTo(0));
    }

    [Test]
    public async Task MissedSchedule_IsSkippedAndRecalculated()
    {
        var now = new DateTimeOffset(2026, 1, 6, 12, 0, 0, TimeSpan.Zero);
        var schedule = new Schedule
        {
            Id = "s1",
            RobotId = "r1",
            Name = "Missed",
            Enabled = true,
            Trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 60 },
            NextRunAt = now.AddMinutes(-30)
        };

        var schedules = new List<Schedule> { schedule };
        var queue = new RunQueue();
        bool missedFired = false;

        var service = new SchedulerService(() => schedules, queue, TimeSpan.FromMilliseconds(50), () => now);
        service.ScheduleMissed += _ => missedFired = true;

        service.Start();
        await WaitUntilAsync(() => missedFired);
        service.Stop();

        Assert.Multiple(() =>
        {
            Assert.That(queue.Count, Is.EqualTo(0), "пропущенный запуск не должен ставиться в очередь");
            Assert.That(schedule.NextRunAt, Is.EqualTo(now.AddMinutes(60)));
        });
    }

    [Test]
    public async Task NextRunAt_IsPersistedAfterFire()
    {
        var now = new DateTimeOffset(2026, 1, 6, 12, 0, 0, TimeSpan.Zero);
        var schedule = new Schedule
        {
            Id = "s1",
            RobotId = "r1",
            Name = "Persisted",
            Enabled = true,
            Trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 60 },
            NextRunAt = now
        };

        var schedules = new List<Schedule> { schedule };
        var queue = new RunQueue();
        int saves = 0;

        var service = new SchedulerService(
            () => schedules,
            queue,
            TimeSpan.FromMilliseconds(50),
            () => now,
            _ => saves++);

        service.Start();
        await WaitUntilAsync(() => queue.Count > 0);
        service.Stop();

        Assert.That(saves, Is.GreaterThan(0));
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        int waited = 0;

        while (!condition())
        {
            if (waited >= timeoutMs)
            {
                Assert.Fail("не дождались условия за " + timeoutMs + " мс");
            }

            await Task.Delay(20);
            waited += 20;
        }
    }
}