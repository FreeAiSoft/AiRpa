using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

using Microsoft.Win32;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Services;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>Реестр роботов: добавить пакет, удалить, запустить сейчас.</summary>
    public sealed class RobotsViewModel : ObservableObject
    {
        private readonly RobotRegistryService _registry;
        private readonly RunQueue _queue;
        private readonly RunStore _runStore;
        private RobotDefinition _selectedRobot;

        public RobotsViewModel(RobotRegistryService registry, RunQueue queue, RunStore runStore)
        {
            _registry = registry;
            _queue = queue;
            _runStore = runStore;

            AddCommand = new RelayCommand(Add);
            DeleteCommand = new RelayCommand(Delete, () => SelectedRobot != null);
            RunNowCommand = new RelayCommand(RunNow, () => SelectedRobot != null);
        }

        public ObservableCollection<RobotDefinition> Robots { get; } = new ObservableCollection<RobotDefinition>();

        public RobotDefinition SelectedRobot
        {
            get { return _selectedRobot; }
            set
            {
                if (Set(ref _selectedRobot, value))
                {
                    DeleteCommand.RaiseCanExecuteChanged();
                    RunNowCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public RelayCommand AddCommand { get; }

        public RelayCommand DeleteCommand { get; }

        public RelayCommand RunNowCommand { get; }

        public void Refresh()
        {
            Robots.Clear();

            foreach (RobotDefinition robot in _registry.GetAll())
            {
                Robots.Add(robot);
            }
        }

        private void Add()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Выберите пакет робота (robot.zip)",
                Filter = "Пакет робота (*.zip)|*.zip|Все файлы (*.*)|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            if (_registry.RegisterFromPackage(dialog.FileName, out RobotDefinition robot, out string error))
            {
                Refresh();
                SelectedRobot = robot;
            }
            else
            {
                MessageBox.Show(error, "Регистрация робота", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Delete()
        {
            if (SelectedRobot == null)
            {
                return;
            }

            if (!_registry.Remove(SelectedRobot.Id, out string error))
            {
                MessageBox.Show(error, "Удаление робота", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Refresh();
        }

        private void RunNow()
        {
            if (SelectedRobot == null)
            {
                return;
            }

            var run = new RunRecord
            {
                RunId = Guid.NewGuid().ToString("N"),
                RobotId = SelectedRobot.Id,
                RobotName = SelectedRobot.Name,
                Trigger = RunTrigger.Manual,
                Status = RunStatus.Queued
            };

            UpsertRun(run);

            _queue.Enqueue(new QueueItem
            {
                RunId = run.RunId,
                RobotId = SelectedRobot.Id,
                EnqueuedAt = DateTimeOffset.UtcNow,
                Trigger = RunTrigger.Manual
            });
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
    }
}