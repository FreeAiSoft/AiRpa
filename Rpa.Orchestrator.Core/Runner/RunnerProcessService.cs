using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using RPA.Runner;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Services;

namespace Rpa.Orchestrator.Core.Runner
{
    /// <summary>Контракт запуска робота отдельным процессом.</summary>
    public interface IRunnerProcessService
    {
        event Action<RunRecord> RunStarted;

        event Action<RunRecord, RunnerOutcome> RunCompleted;

        Task<RunnerOutcome> RunAsync(RunRecord run, RobotDefinition robot, CancellationToken cancellationToken);

        void Cancel(string runId);
    }

    /// <summary>
    /// Запускает робота отдельным процессом <c>RpaRunner.exe</c> и читает его <c>result.json</c>.
    /// Ожидание процесса асинхронное — UI-поток не блокируется.
    /// </summary>
    public sealed class RunnerProcessService : IRunnerProcessService, IDisposable
    {
        private readonly string _runnerPath;
        private readonly string _packageCacheRoot;
        private readonly string _runRootDirectory;
        private readonly ConcurrentDictionary<string, RunningRun> _running =
            new ConcurrentDictionary<string, RunningRun>(StringComparer.Ordinal);
        private int _disposed;

        public RunnerProcessService(string runnerPath, string packageCacheRoot, string runRootDirectory)
        {
            if (string.IsNullOrWhiteSpace(runnerPath))
            {
                throw new ArgumentException("Путь к раннеру не указан.", nameof(runnerPath));
            }

            _runnerPath = Path.GetFullPath(runnerPath);
            _packageCacheRoot = packageCacheRoot;
            _runRootDirectory = runRootDirectory;
        }

        public event Action<RunRecord> RunStarted;

        public event Action<RunRecord, RunnerOutcome> RunCompleted;

        public void Cancel(string runId)
        {
            if (string.IsNullOrWhiteSpace(runId))
            {
                return;
            }

            if (_running.TryGetValue(runId, out RunningRun running))
            {
                running.Cancel();
            }
        }

        public async Task<RunnerOutcome> RunAsync(RunRecord run, RobotDefinition robot, CancellationToken cancellationToken)
        {
            if (run == null)
            {
                throw new ArgumentNullException(nameof(run));
            }

            if (robot == null)
            {
                throw new ArgumentNullException(nameof(robot));
            }

            string runDirectory = Path.Combine(
                string.IsNullOrWhiteSpace(_runRootDirectory) ? Path.GetTempPath() : _runRootDirectory,
                run.RunId);
            Directory.CreateDirectory(runDirectory);

            string resultPath = Path.Combine(runDirectory, "result.json");
            string logPath = Path.Combine(runDirectory, "run.jsonl");

            run.ResultPath = resultPath;
            run.LogPath = logPath;
            run.StartedAt = DateTimeOffset.UtcNow;
            run.FinishedAt = null;
            run.DurationMs = 0;
            run.State = "NotStarted";
            run.ErrorText = string.Empty;
            run.Status = RunStatus.Running;

            var outcome = new RunnerOutcome { RunId = run.RunId, State = "NotStarted" };

            RunStarted?.Invoke(run);

            try
            {
                if (!File.Exists(_runnerPath))
                {
                    outcome.ExitCode = RunnerExitCode.LoadFailed;
                    outcome.State = "LoadFailed";
                    outcome.ErrorText = "раннер не найден: " + _runnerPath;
                    FillRun(run, outcome);
                    RunCompleted?.Invoke(run, outcome);
                    return outcome;
                }

                string[] args = RunnerCommandBuilder.Build(
                    robot,
                    run.RunId,
                    resultPath,
                    logPath,
                    _packageCacheRoot);

                var startInfo = new ProcessStartInfo(_runnerPath, RunnerCommandBuilder.BuildArguments(args))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                string workingDirectory = Path.GetDirectoryName(_runnerPath);

                if (!string.IsNullOrEmpty(workingDirectory))
                {
                    startInfo.WorkingDirectory = workingDirectory;
                }

                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (var process = new Process { StartInfo = startInfo })
                {
                    if (!process.Start())
                    {
                        outcome.ExitCode = RunnerExitCode.LoadFailed;
                        outcome.State = "LoadFailed";
                        outcome.ErrorText = "не удалось запустить раннер: " + _runnerPath;
                        FillRun(run, outcome);
                        RunCompleted?.Invoke(run, outcome);
                        return outcome;
                    }

                    var running = new RunningRun(process, linked);
                    _running[run.RunId] = running;

                    Task<string> stdoutTask = ReadAsync(process.StandardOutput);
                    Task<string> stderrTask = ReadAsync(process.StandardError);

                    int timeoutMs = ((robot.TimeoutSeconds > 0 ? robot.TimeoutSeconds : 300) + 30) * 1000;
                    Task exitTask = Task.Run(() => process.WaitForExit());
                    Task delayTask = Task.Delay(timeoutMs, linked.Token);

                    Task finished = await Task.WhenAny(exitTask, delayTask).ConfigureAwait(false);

                    string stdout = await AwaitText(stdoutTask).ConfigureAwait(false);
                    string stderr = await AwaitText(stderrTask).ConfigureAwait(false);

                    if (linked.IsCancellationRequested)
                    {
                        running.KillTree();
                        outcome.ExitCode = RunnerExitCode.Cancelled;
                        outcome.State = "Cancelled";
                        outcome.ErrorText = "прогон отменён";
                    }
                    else if (finished == delayTask)
                    {
                        running.KillTree();
                        outcome.ExitCode = RunnerExitCode.TimedOut;
                        outcome.State = "TimedOut";
                        outcome.TimedOut = true;
                        outcome.ErrorText = "превышен предел времени прогона";
                    }
                    else
                    {
                        int exitCode = process.ExitCode;
                        outcome.ExitCode = (RunnerExitCode)exitCode;

                        if (!RunnerResultReader.TryRead(resultPath, out RunnerOutcome parsed, out string readError))
                        {
                            outcome.State = outcome.ExitCode.ToString();
                            outcome.ErrorText = readError;

                            if (!string.IsNullOrWhiteSpace(stderr))
                            {
                                outcome.ErrorText += (string.IsNullOrWhiteSpace(outcome.ErrorText) ? string.Empty : "; ") + stderr;
                            }
                        }
                        else
                        {
                            outcome = parsed;
                        }
                    }

                    await EnsureExitedAsync(exitTask).ConfigureAwait(false);

                    if (string.IsNullOrWhiteSpace(outcome.ErrorText) && !string.IsNullOrWhiteSpace(stderr))
                    {
                        outcome.ErrorText = stderr;
                    }

                    if (string.IsNullOrWhiteSpace(outcome.State))
                    {
                        outcome.State = outcome.ExitCode.ToString();
                    }

                    _running.TryRemove(run.RunId, out _);
                }
            }
            catch (Exception ex)
            {
                outcome.ExitCode = outcome.ExitCode == RunnerExitCode.Success
                    ? RunnerExitCode.LoadFailed
                    : outcome.ExitCode;
                outcome.State = "LoadFailed";
                outcome.ErrorText = ex.Message;
            }
            finally
            {
                _running.TryRemove(run.RunId, out _);
            }

            FillRun(run, outcome);
            RunCompleted?.Invoke(run, outcome);
            return outcome;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            foreach (RunningRun running in _running.Values)
            {
                running.KillTree();
                running.Dispose();
            }

            _running.Clear();
        }

        private static Task<string> ReadAsync(StreamReader reader)
        {
            return reader.ReadToEndAsync();
        }

        private static async Task<string> AwaitText(Task<string> task)
        {
            try
            {
                return await task.ConfigureAwait(false) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static async Task EnsureExitedAsync(Task exitTask)
        {
            try
            {
                await Task.WhenAny(exitTask, Task.Delay(5000)).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        private static void FillRun(RunRecord run, RunnerOutcome outcome)
        {
            try
            {
                run.Status = RunStatusMapper.FromExitCode(outcome.ExitCode);
            }
            catch (ArgumentOutOfRangeException)
            {
                run.Status = RunStatus.Failed;
            }

            run.ExitCode = (int)outcome.ExitCode;
            run.State = outcome.State;

            if (run.Outputs == null)
            {
                run.Outputs = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);
            }
            else
            {
                run.Outputs.Clear();
            }

            foreach (var pair in outcome.Outputs)
            {
                run.Outputs[pair.Key] = pair.Value;
            }

            run.ErrorText = outcome.ErrorText ?? string.Empty;

            if (outcome.StartedAt != default(DateTimeOffset))
            {
                run.StartedAt = outcome.StartedAt;
            }

            if (outcome.FinishedAt != default(DateTimeOffset))
            {
                run.FinishedAt = outcome.FinishedAt;
            }
            else
            {
                run.FinishedAt = DateTimeOffset.UtcNow;
            }

            run.DurationMs = run.StartedAt.HasValue && run.FinishedAt.HasValue
                ? (long)(run.FinishedAt.Value - run.StartedAt.Value).TotalMilliseconds
                : 0L;
        }

        private sealed class RunningRun : IDisposable
        {
            private readonly Process _process;
            private readonly CancellationTokenSource _cts;

            public RunningRun(Process process, CancellationTokenSource cts)
            {
                _process = process;
                _cts = cts;
            }

            public void Cancel()
            {
                try
                {
                    _cts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }

                KillTree();
            }

            public void KillTree()
            {
                KillProcessTree(_process.Id);
            }

            public void Dispose()
            {
                _cts.Dispose();
                _process.Dispose();
            }
        }

        private static void KillProcessTree(int processId)
        {
            try
            {
                var startInfo = new ProcessStartInfo("taskkill.exe", "/PID " + processId + " /T /F")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using (var killer = Process.Start(startInfo))
                {
                    if (killer != null)
                    {
                        killer.WaitForExit(10000);
                    }
                }
            }
            catch
            {
                // Лучшее усилие: главный процесс может уже завершиться сам.
            }
        }
    }
}