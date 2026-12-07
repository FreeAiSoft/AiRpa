using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Scheduling;
using Rpa.Orchestrator.Core.Services;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>Правила повтора: создать/удалить/включить, показать следующий запуск.</summary>
    public sealed class SchedulerViewModel : ObservableObject
    {
        private readonly ScheduleStore _scheduleStore;
        private readonly RobotRegistryService _robots;
        private readonly List<RobotDefinition> _robotList;

        private string _name = "Новое расписание";
        private string _selectedTriggerKind = ScheduleTriggerKind.Interval.ToString();
        private RobotDefinition _selectedRobot;
        private int _intervalMinutes = 60;
        private int _hour = 9;
        private int _minute = 0;
        private string _cron = "0 * * * *";
        private Schedule _selectedSchedule;

        public SchedulerViewModel(ScheduleStore scheduleStore, RobotRegistryService robots, RunQueue queue)
        {
            _scheduleStore = scheduleStore;
            _robots = robots;
            _robotList = robots.GetAll().ToList();

            AddCommand = new RelayCommand(Add, () => SelectedRobot != null);
            DeleteCommand = new RelayCommand(Delete, () => SelectedSchedule != null);
            ToggleCommand = new RelayCommand(Toggle, () => SelectedSchedule != null);
            RefreshCommand = new RelayCommand(Refresh);
        }

        public ObservableCollection<Schedule> Schedules { get; } = new ObservableCollection<Schedule>();

        public ObservableCollection<RobotDefinition> Robots { get; } = new ObservableCollection<RobotDefinition>();

        public string[] TriggerKinds { get; } =
        {
            ScheduleTriggerKind.Interval.ToString(),
            ScheduleTriggerKind.Daily.ToString(),
            ScheduleTriggerKind.Weekly.ToString(),
            ScheduleTriggerKind.Cron.ToString()
        };

        public string Name
        {
            get { return _name; }
            set { Set(ref _name, value); }
        }

        public string SelectedTriggerKind
        {
            get { return _selectedTriggerKind; }
            set { Set(ref _selectedTriggerKind, value); }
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

        public int IntervalMinutes
        {
            get { return _intervalMinutes; }
            set { Set(ref _intervalMinutes, value); }
        }

        public int Hour
        {
            get { return _hour; }
            set { Set(ref _hour, value); }
        }

        public int Minute
        {
            get { return _minute; }
            set { Set(ref _minute, value); }
        }

        public string Cron
        {
            get { return _cron; }
            set { Set(ref _cron, value); }
        }

        public Schedule SelectedSchedule
        {
            get { return _selectedSchedule; }
            set
            {
                if (Set(ref _selectedSchedule, value))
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
            Schedules.Clear();

            foreach (Schedule schedule in _scheduleStore.GetAll().OrderBy(s => s.NextRunAt))
            {
                Schedules.Add(schedule);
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
            var trigger = BuildTrigger();

            if (!ScheduleEvaluator.TryValidate(trigger, out string error))
            {
                System.Windows.MessageBox.Show(error, "Расписание", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            var schedule = new Schedule
            {
                Id = Guid.NewGuid().ToString("N"),
                RobotId = SelectedRobot.Id,
                Name = string.IsNullOrWhiteSpace(Name) ? "Без имени" : Name,
                Enabled = true,
                Trigger = trigger,
                CreatedAt = DateTimeOffset.UtcNow,
                NextRunAt = ScheduleEvaluator.GetNextRunAt(trigger, DateTimeOffset.UtcNow)
            };

            List<Schedule> schedules = new List<Schedule>(_scheduleStore.GetAll()) { schedule };
            _scheduleStore.Save(schedules);
            Refresh();
        }

        private void Delete()
        {
            if (SelectedSchedule == null)
            {
                return;
            }

            List<Schedule> schedules = new List<Schedule>(_scheduleStore.GetAll());
            schedules.RemoveAll(s => string.Equals(s.Id, SelectedSchedule.Id, StringComparison.Ordinal));
            _scheduleStore.Save(schedules);
            Refresh();
        }

        private void Toggle()
        {
            if (SelectedSchedule == null)
            {
                return;
            }

            SelectedSchedule.Enabled = !SelectedSchedule.Enabled;

            List<Schedule> schedules = new List<Schedule>(_scheduleStore.GetAll());
            int index = schedules.FindIndex(s => string.Equals(s.Id, SelectedSchedule.Id, StringComparison.Ordinal));

            if (index >= 0)
            {
                schedules[index] = SelectedSchedule;
                _scheduleStore.Save(schedules);
                Refresh();
            }
        }

        private ScheduleTrigger BuildTrigger()
        {
            if (Enum.TryParse(SelectedTriggerKind, out ScheduleTriggerKind kind))
            {
                return new ScheduleTrigger
                {
                    Kind = kind,
                    IntervalMinutes = IntervalMinutes,
                    Hour = Hour,
                    Minute = Minute,
                    DaysOfWeek = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday },
                    Cron = Cron
                };
            }

            return new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 60 };
        }
    }
}