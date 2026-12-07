using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Services;

namespace Rpa.Orchestrator.Core.Scheduling
{
    /// <summary>
    /// Фоновый цикл планировщика: находит созревшие правила повтора, ставит их в очередь
    /// и пересчитывает <c>NextRunAt</c>. Пропущенные запуски (пока приложение было закрыто)
    /// в v1 не порождают очередь задним числом.
    /// </summary>
    public sealed class SchedulerService : IDisposable
    {
        private readonly Func<IReadOnlyList<Schedule>> _scheduleProvider;
        private readonly IRunQueue _queue;
        private readonly TimeSpan _tickInterval;
        private readonly Func<DateTimeOffset> _utcNow;
        private readonly Action<IReadOnlyList<Schedule>> _scheduleSaver;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private Task _loop;
        private int _disposed;

        public SchedulerService(
            Func<IReadOnlyList<Schedule>> scheduleProvider,
            IRunQueue queue,
            TimeSpan tickInterval,
            Func<DateTimeOffset> utcNow,
            Action<IReadOnlyList<Schedule>> scheduleSaver = null)
        {
            _scheduleProvider = scheduleProvider ?? throw new ArgumentNullException(nameof(scheduleProvider));
            _queue = queue ?? throw new ArgumentNullException(nameof(queue));
            _tickInterval = tickInterval <= TimeSpan.Zero ? TimeSpan.FromSeconds(20) : tickInterval;
            _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
            _scheduleSaver = scheduleSaver;
        }

        public event Action<Schedule, RunRecord> ScheduleTriggered;

        public event Action<Schedule> ScheduleMissed;

        public void Start()
        {
            if (_loop != null)
            {
                return;
            }

            _loop = Task.Run(LoopAsync);
        }

        public void Stop()
        {
            _cts.Cancel();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _cts.Cancel();
            _cts.Dispose();
        }

        private async Task LoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                Tick();

                try
                {
                    await Task.Delay(_tickInterval, _cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private void Tick()
        {
            IReadOnlyList<Schedule> schedules = _scheduleProvider();

            if (schedules == null)
            {
                return;
            }

            DateTimeOffset now = _utcNow();
            bool changed = false;

            foreach (Schedule schedule in schedules)
            {
                if (schedule == null || !schedule.Enabled)
                {
                    continue;
                }

                if (schedule.NextRunAt == null)
                {
                    schedule.NextRunAt = ScheduleEvaluator.GetNextRunAt(schedule.Trigger, now);
                    changed = true;
                    continue;
                }

                if (schedule.NextRunAt > now)
                {
                    continue;
                }

                bool missed = (now - schedule.NextRunAt.Value) > _tickInterval;

                if (missed)
                {
                    ScheduleMissed?.Invoke(schedule);
                }
                else
                {
                    var run = new RunRecord
                    {
                        RunId = Guid.NewGuid().ToString("N"),
                        RobotId = schedule.RobotId,
                        RobotName = string.Empty,
                        Trigger = RunTrigger.Schedule,
                        ScheduleName = schedule.Name,
                        Status = RunStatus.Queued
                    };

                    _queue.Enqueue(new QueueItem
                    {
                        RunId = run.RunId,
                        RobotId = schedule.RobotId,
                        EnqueuedAt = now,
                        Trigger = RunTrigger.Schedule,
                        ScheduleName = schedule.Name
                    });

                    schedule.LastRunAt = now;
                    ScheduleTriggered?.Invoke(schedule, run);
                }

                schedule.NextRunAt = ScheduleEvaluator.GetNextRunAt(schedule.Trigger, now);
                changed = true;
            }

            if (changed)
            {
                _scheduleSaver?.Invoke(schedules);
            }
        }
    }
}