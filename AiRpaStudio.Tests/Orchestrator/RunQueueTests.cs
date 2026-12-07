using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using RPA.Runner;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Runner;
using Rpa.Orchestrator.Core.Services;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class RunQueueTests
{
    [Test]
    public void Enqueue_Dequeue_FifoOrder()
    {
        var queue = new RunQueue();

        queue.Enqueue(new QueueItem { RunId = "1", RobotId = "a" });
        queue.Enqueue(new QueueItem { RunId = "2", RobotId = "a" });
        queue.Enqueue(new QueueItem { RunId = "3", RobotId = "a" });

        Assert.Multiple(() =>
        {
            Assert.That(queue.Count, Is.EqualTo(3));
            Assert.That(queue.TryDequeue(out QueueItem first), Is.True);
            Assert.That(first.RunId, Is.EqualTo("1"));
            Assert.That(queue.TryDequeue(out QueueItem second), Is.True);
            Assert.That(second.RunId, Is.EqualTo("2"));
            Assert.That(queue.TryDequeue(out QueueItem third), Is.True);
            Assert.That(third.RunId, Is.EqualTo("3"));
            Assert.That(queue.TryDequeue(out _), Is.False);
        });
    }

    [Test]
    public void Remove_RemovesMatchingRunId()
    {
        var queue = new RunQueue();
        queue.Enqueue(new QueueItem { RunId = "keep", RobotId = "a" });
        queue.Enqueue(new QueueItem { RunId = "drop", RobotId = "a" });

        bool removed = queue.Remove("drop");

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.True);
            Assert.That(queue.Count, Is.EqualTo(1));
            Assert.That(queue.TryDequeue(out QueueItem remaining), Is.True);
            Assert.That(remaining.RunId, Is.EqualTo("keep"));
        });
    }

    [Test]
    public async Task TwoItems_LimitOne_RunSequentially()
    {
        var queue = new RunQueue();
        var fake = new FakeRunnerProcessService { DelayMs = 30 };
        var robot = new RobotDefinition { Id = "r", Name = "Robot" };

        queue.Enqueue(new QueueItem { RunId = "run-1", RobotId = "r" });
        queue.Enqueue(new QueueItem { RunId = "run-2", RobotId = "r" });

        var dispatcher = new RunDispatcher(queue, fake, 1, id => robot);

        dispatcher.Start();
        await WaitUntilAsync(() => fake.RunCalls == 2);
        await dispatcher.StopAsync();

        Assert.Multiple(() =>
        {
            Assert.That(fake.RunCalls, Is.EqualTo(2));
            Assert.That(fake.MaxActive, Is.EqualTo(1), "лимит параллельности 1 нарушен");
        });
    }

    [Test]
    public async Task RunStateChanged_FiresOnRunningAndCompleted()
    {
        var queue = new RunQueue();
        var fake = new FakeRunnerProcessService { DelayMs = 10 };
        var robot = new RobotDefinition { Id = "r", Name = "Robot" };
        var statuses = new List<RunStatus>();

        var dispatcher = new RunDispatcher(queue, fake, 1, id => robot);
        dispatcher.RunStateChanged += run => statuses.Add(run.Status);

        queue.Enqueue(new QueueItem { RunId = "run-1", RobotId = "r" });

        dispatcher.Start();
        await WaitUntilAsync(() => fake.RunCalls == 1);
        await dispatcher.StopAsync();

        Assert.That(statuses, Does.Contain(RunStatus.Queued));
        Assert.That(statuses, Does.Contain(RunStatus.Running));
        Assert.That(statuses, Does.Contain(RunStatus.Succeeded));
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

    private sealed class FakeRunnerProcessService : IRunnerProcessService
    {
        private readonly object _sync = new object();
        private int _active;

        public int RunCalls;
        public int MaxActive;
        public int DelayMs = 0;

        public event Action<RunRecord> RunStarted;
        public event Action<RunRecord, RunnerOutcome> RunCompleted;

        public async Task<RunnerOutcome> RunAsync(RunRecord run, RobotDefinition robot, CancellationToken cancellationToken)
        {
            lock (_sync)
            {
                _active++;
                RunCalls++;
                MaxActive = Math.Max(MaxActive, _active);
            }

            RunStarted?.Invoke(run);
            run.Status = RunStatus.Running;

            await Task.Delay(DelayMs);

            run.Status = RunStatus.Succeeded;
            run.ExitCode = (int)RunnerExitCode.Success;
            run.State = "Completed";
            run.FinishedAt = DateTimeOffset.UtcNow;

            var outcome = new RunnerOutcome
            {
                RunId = run.RunId,
                ExitCode = RunnerExitCode.Success,
                State = "Completed"
            };

            lock (_sync)
            {
                _active--;
            }

            RunCompleted?.Invoke(run, outcome);
            return outcome;
        }

        public void Cancel(string runId)
        {
        }
    }
}