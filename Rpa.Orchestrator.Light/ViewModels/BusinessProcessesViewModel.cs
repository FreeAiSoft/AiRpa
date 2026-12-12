using System;
using System.Collections.ObjectModel;
using System.Windows;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Services;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>Бизнес-процессы: создать/удалить/включить, привязать к роботу из реестра.</summary>
    public sealed class BusinessProcessesViewModel : ObservableObject
    {
        private readonly BusinessProcessService _service;
        private readonly RobotRegistryService _robots;

        private string _name = string.Empty;
        private string _description = string.Empty;
        private string _robotPath = string.Empty;
        private RobotDefinition _selectedRobot;
        private BusinessProcess _selectedBusinessProcess;

        public BusinessProcessesViewModel(BusinessProcessService service, RobotRegistryService robots)
        {
            _service = service;
            _robots = robots;

            AddCommand = new RelayCommand(Add, () => SelectedRobot != null);
            DeleteCommand = new RelayCommand(Delete, () => SelectedBusinessProcess != null);
            ToggleCommand = new RelayCommand(Toggle, () => SelectedBusinessProcess != null);
            RefreshCommand = new RelayCommand(Refresh);
        }

        public ObservableCollection<BusinessProcess> BusinessProcesses { get; } = new ObservableCollection<BusinessProcess>();

        public ObservableCollection<RobotDefinition> Robots { get; } = new ObservableCollection<RobotDefinition>();

        public string Name
        {
            get { return _name; }
            set { Set(ref _name, value); }
        }

        public string Description
        {
            get { return _description; }
            set { Set(ref _description, value); }
        }

        public string RobotPath
        {
            get { return _robotPath; }
            set { Set(ref _robotPath, value); }
        }

        public RobotDefinition SelectedRobot
        {
            get { return _selectedRobot; }
            set
            {
                if (Set(ref _selectedRobot, value))
                {
                    AddCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public BusinessProcess SelectedBusinessProcess
        {
            get { return _selectedBusinessProcess; }
            set
            {
                if (Set(ref _selectedBusinessProcess, value))
                {
                    DeleteCommand.RaiseCanExecuteChanged();
                    ToggleCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public RelayCommand AddCommand { get; }

        public RelayCommand DeleteCommand { get; }

        public RelayCommand ToggleCommand { get; }

        public RelayCommand RefreshCommand { get; }

        public void Refresh()
        {
            BusinessProcesses.Clear();

            foreach (BusinessProcess process in _service.GetAll())
            {
                BusinessProcesses.Add(process);
            }

            Robots.Clear();

            foreach (RobotDefinition robot in _robots.GetAll())
            {
                Robots.Add(robot);
            }

            if (SelectedRobot == null && Robots.Count > 0)
            {
                SelectedRobot = Robots[0];
            }
        }

        private void Add()
        {
            var process = new BusinessProcess
            {
                Name = string.IsNullOrWhiteSpace(Name) ? "Без имени" : Name.Trim(),
                Description = Description,
                RobotId = SelectedRobot.Id,
                RobotPath = RobotPath,
                Enabled = true
            };

            if (!_service.Create(process, out string error))
            {
                MessageBox.Show(error, "Бизнес-процесс", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Refresh();
        }

        private void Delete()
        {
            if (SelectedBusinessProcess == null)
            {
                return;
            }

            if (!_service.Remove(SelectedBusinessProcess.Id, out string error))
            {
                MessageBox.Show(error, "Бизнес-процесс", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Refresh();
        }

        private void Toggle()
        {
            if (SelectedBusinessProcess == null)
            {
                return;
            }

            SelectedBusinessProcess.Enabled = !SelectedBusinessProcess.Enabled;

            if (!_service.Update(SelectedBusinessProcess, out string error))
            {
                MessageBox.Show(error, "Бизнес-процесс", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Refresh();
        }
    }
}
