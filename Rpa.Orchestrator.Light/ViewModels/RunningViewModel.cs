using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Runner;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>Текущие прогоны: прошедшее время и отмена.</summary>
    public sealed class RunningViewModel : ObservableObject, IDisposable
    {
        private readonly RunStore _runStore;
        private readonly IRunnerProcessService _runner;
        private readonly DispatcherTimer _timer;
        private RunningItem _selectedItem;

        public RunningViewModel(RunStore runStore, IRunnerProcessService runner)
        {
            _runStore = runStore;
            _runner = runner;

            CancelCommand = new RelayCommand(Cancel, () => SelectedItem != null);

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, __) => Refresh();
            _timer.Start();
        }

        public ObservableCollection<RunningItem> Runs { get; } = new ObservableCollection<RunningItem>();

        public RunningItem SelectedItem
        {
            get { return _selectedItem; }
            set
            {
                if (Set(ref _selectedItem, value))
                {
                    CancelCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public RelayCommand CancelCommand { get; }

        public void Refresh()
        {
            Runs.Clear();

            foreach (RunRecord run in _runStore.GetAll()
                .Where(r => r.Status == RunStatus.Running)
                .OrderByDescending(r => r.StartedAt))
            {
                Runs.Add(new RunningItem(run));
            }
        }

        public void Dispose()
        {
            _timer.Stop();
        }

        private void Cancel()
        {
            if (SelectedItem != null)
            {
                _runner.Cancel(SelectedItem.RunId);
            }
        }

        public sealed class RunningItem
        {
            public RunningItem(RunRecord run)
            {
                Run = run;
            }

            public RunRecord Run { get; }

            public string RunId
            {
                get { return Run.RunId; }
            }

            public string RobotName
            {
                get { return Run.RobotName; }
            }

            public DateTimeOffset? StartedAt
            {
                get { return Run.StartedAt; }
            }

            public string Elapsed
            {
                get
                {
                    if (Run.StartedAt == null)
                    {
                        return "—";
                    }

                    TimeSpan elapsed = DateTimeOffset.UtcNow - Run.StartedAt.Value;

                    if (elapsed < TimeSpan.Zero)
                    {
                        elapsed = TimeSpan.Zero;
                    }

                    return elapsed.ToString(@"hh\:mm\:ss");
                }
            }
        }
    }
}