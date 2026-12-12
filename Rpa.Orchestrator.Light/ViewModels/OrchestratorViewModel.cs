using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Runner;
using Rpa.Orchestrator.Core.Scheduling;
using Rpa.Orchestrator.Core.Services;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>
    /// Главная ViewModel: создаёт сервисы ядра, связывает очередь/диспетчер/планировщик
    /// с журналом и предоставляет секционные ViewModel для вкладок.
    /// </summary>
    public sealed class OrchestratorViewModel : ObservableObject, IDisposable
    {
        private readonly JsonAppDataStore _store;
        private readonly RobotRegistryService _robots;
        private readonly BusinessProcessService _businessProcesses;
        private readonly RunStore _runStore;
        private readonly ScheduleStore _scheduleStore;
        private readonly RunQueue _queue;
        private readonly RunnerProcessService _runner;
        private readonly RunDispatcher _dispatcher;
        private readonly SchedulerService _scheduler;

        public OrchestratorViewModel()
        {
            string baseDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RPA",
                "Orchestrator");

            _store = new JsonAppDataStore(baseDirectory);
            _robots = new RobotRegistryService(_store);
            _businessProcesses = new BusinessProcessService(_store);
            _runStore = new RunStore(_store);
            _scheduleStore = new ScheduleStore(_store);
            SettingsStore settingsStore = new SettingsStore(_store);
            _queue = new RunQueue();

            OrchestratorSettings settings = settingsStore.Get();

            if (!RunnerLocator.TryLocate(settings, out string runnerPath, out _))
            {
                runnerPath = Path.Combine(baseDirectory, "RpaRunner.exe");
            }

            string packageCacheRoot = string.IsNullOrWhiteSpace(settings.PackageCacheRoot)
                ? Path.Combine(baseDirectory, "package-cache")
                : settings.PackageCacheRoot;
            string runRoot = Path.Combine(baseDirectory, "runs");

            _runner = new RunnerProcessService(runnerPath, packageCacheRoot, runRoot);
            _dispatcher = new RunDispatcher(_queue, _runner, settings.MaxParallelRuns, ResolveRobot);
            _scheduler = new SchedulerService(
                () => _scheduleStore.GetAll(),
                _queue,
                TimeSpan.FromSeconds(20),
                () => DateTimeOffset.UtcNow,
                list => _scheduleStore.Save(list));

            Robots = new RobotsViewModel(_robots, _queue, _runStore);
            Journal = new JournalViewModel(_runStore);
            Queue = new QueueViewModel(_queue, _runStore);
            Running = new RunningViewModel(_runStore, _runner);
            Scheduler = new SchedulerViewModel(_scheduleStore, _robots, _queue);
            Settings = new SettingsViewModel(settingsStore);
            BusinessProcesses = new BusinessProcessesViewModel(_businessProcesses, _robots);

            _dispatcher.RunStateChanged += OnRunStateChanged;
            _scheduler.ScheduleTriggered += OnScheduleTriggered;

            RestoreState();
            RefreshAll();
            _dispatcher.Start();
            _scheduler.Start();
        }

        public RobotsViewModel Robots { get; }
        public BusinessProcessesViewModel BusinessProcesses { get; }

        public JournalViewModel Journal { get; }

        public QueueViewModel Queue { get; }

        public RunningViewModel Running { get; }

        public SchedulerViewModel Scheduler { get; }

        public SettingsViewModel Settings { get; }

        public void RefreshAll()
        {
            Robots.Refresh();
            BusinessProcesses.Refresh();
            Journal.Refresh();
            Queue.Refresh();
            Running.Refresh();
            Scheduler.Refresh();
        }

        public void Dispose()
        {
            _scheduler.Dispose();
            _dispatcher.Dispose();
            _runner.Dispose();
            Running.Dispose();
        }

        private RobotDefinition ResolveRobot(string robotId)
        {
            return _robots.GetAll().FirstOrDefault(r => string.Equals(r.Id, robotId, StringComparison.Ordinal));
        }

        private void OnRunStateChanged(RunRecord run)
        {
            Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
            {
                UpsertRun(run);
                Journal.Refresh();
                Queue.Refresh();
                Running.Refresh();
            }));
        }

        private void OnScheduleTriggered(Schedule schedule, RunRecord run)
        {
            Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
            {
                UpsertRun(run);
                Journal.Refresh();
                Queue.Refresh();
            }));
        }

        private void UpsertRun(RunRecord run)
        {
            List<RunRecord> runs = new List<RunRecord>(_runStore.GetAll());
            int index = runs.FindIndex(r => string.Equals(r.RunId, run.RunId, StringComparison.Ordinal));

            if (index >= 0)
            {
                runs[index] = run;
            }
            else
            {
                runs.Add(run);
            }

            _runStore.Save(runs);
        }

        private void RestoreState()
        {
            List<RunRecord> runs = new List<RunRecord>(_runStore.GetAll());
            bool changed = false;

            foreach (RunRecord run in runs)
            {
                if (run.Status == RunStatus.Running)
                {
                    run.Status = RunStatus.Interrupted;
                    run.FinishedAt = DateTimeOffset.UtcNow;
                    changed = true;
                }
            }

            if (changed)
            {
                _runStore.Save(runs);
            }
        }
    }
}