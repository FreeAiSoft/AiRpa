using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Runner;

namespace Rpa.Orchestrator.Core.Services
{
    /// <summary>
    /// Достаёт элементы из очереди и запускает их через <see cref="IRunnerProcessService"/>
    /// с ограничением параллельности (по умолчанию 1).
    /// </summary>
    public sealed class RunDispatcher : IDisposable
    {
        private readonly IRunQueue _queue;
        private readonly IRunnerProcessService _runner;
        private readonly int _maxParallelRuns;
        private readonly Func<string, RobotDefinition> _robotResolver;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly List<Task> _workers = new List<Task>();
        private int _disposed;

        public RunDispatcher(
            IRunQueue queue,
            IRunnerProcessService runner,
            int maxParallelRuns,
            Func<string, RobotDefinition> robotResolver)
        {
            _queue = queue ?? throw new ArgumentNullException(nameof(queue));
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
            _maxParallelRuns = maxParallelRuns <= 0 ? 1 : maxParallelRuns;
            _robotResolver = robotResolver ?? throw new ArgumentNullException(nameof(robotResolver));
        }

        public event Action<RunRecord> RunStateChanged;

        public void Start()
        {
            for (int i = 0; i < _maxParallelRuns; i++)
            {
                _workers.Add(Task.Run(() => WorkerLoopAsync()));
            }
        }

        public async Task StopAsync()
        {
            if (_disposed != 0)
            {
                return;
            }

            _cts.Cancel();

            try
            {
                await Task.WhenAll(_workers).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (AggregateException)
            {
            }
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

        private async Task WorkerLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                if (_queue.TryDequeue(out QueueItem item))
                {
                    try
                    {
                        await RunOneAsync(item).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (_cts.IsCancellationRequested)
                    {
                        break;
                    }
                    catch
                    {
                        // Ошибка одного прогона не должна останавливать воркер очереди.
                    }

                    continue;
                }

                try
                {
                    await Task.Delay(50, _cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task RunOneAsync(QueueItem item)
        {
            RobotDefinition robot = _robotResolver(item.RobotId);

            var run = new RunRecord
            {
                RunId = item.RunId,
                RobotId = item.RobotId,
                RobotName = robot?.Name ?? item.RobotId,
                Trigger = item.Trigger,
                ScheduleName = item.ScheduleName,
                Status = RunStatus.Queued
            };

            RunStateChanged?.Invoke(run);

            if (robot == null)
            {
                run.Status = RunStatus.NotBuilt;
                run.ErrorText = "робот с идентификатором «" + item.RobotId + "» не найден";
                run.FinishedAt = DateTimeOffset.UtcNow;
                RunStateChanged?.Invoke(run);
                return;
            }

            run.Status = RunStatus.Running;
            RunStateChanged?.Invoke(run);

            await _runner.RunAsync(run, robot, _cts.Token).ConfigureAwait(false);

            RunStateChanged?.Invoke(run);
        }
    }
}