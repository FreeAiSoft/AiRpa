using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>Журнал прогонов: список, фильтр по статусу и роботу, детали.</summary>
    public sealed class JournalViewModel : ObservableObject
    {
        private readonly RunStore _runStore;
        private string _statusFilter = "Все";
        private string _searchText = string.Empty;
        private RunRecord _selectedRun;

        public JournalViewModel(RunStore runStore)
        {
            _runStore = runStore;
            RefreshCommand = new RelayCommand(Refresh);
        }

        public ObservableCollection<RunRecord> Runs { get; } = new ObservableCollection<RunRecord>();

        public string[] StatusFilters { get; } =
        {
            "Все",
            RunStatus.Succeeded.ToString(),
            RunStatus.Failed.ToString(),
            RunStatus.Cancelled.ToString(),
            RunStatus.TimedOut.ToString(),
            RunStatus.Running.ToString(),
            RunStatus.Queued.ToString()
        };

        public string StatusFilter
        {
            get { return _statusFilter; }
            set
            {
                if (Set(ref _statusFilter, value))
                {
                    Refresh();
                }
            }
        }

        public string SearchText
        {
            get { return _searchText; }
            set
            {
                if (Set(ref _searchText, value))
                {
                    Refresh();
                }
            }
        }

        public RunRecord SelectedRun
        {
            get { return _selectedRun; }
            set
            {
                if (Set(ref _selectedRun, value))
                {
                    OnPropertyChanged(nameof(OutputsText));
                    OnPropertyChanged(nameof(ErrorText));
                    OnPropertyChanged(nameof(LogTail));
                }
            }
        }

        public RelayCommand RefreshCommand { get; }

        public string OutputsText
        {
            get
            {
                if (SelectedRun == null || SelectedRun.Outputs == null || SelectedRun.Outputs.Count == 0)
                {
                    return "—";
                }

                return string.Join(Environment.NewLine, SelectedRun.Outputs.Select(p => p.Key + " = " + p.Value));
            }
        }

        public string ErrorText
        {
            get { return string.IsNullOrWhiteSpace(SelectedRun?.ErrorText) ? "—" : SelectedRun.ErrorText; }
        }

        public string LogTail
        {
            get { return ReadLogTail(SelectedRun); }
        }

        public void Refresh()
        {
            Runs.Clear();

            foreach (RunRecord run in _runStore.GetAll()
                .OrderByDescending(r => r.StartedAt)
                .Where(Matches))
            {
                Runs.Add(run);
            }
        }

        private bool Matches(RunRecord run)
        {
            if (!string.Equals(StatusFilter, "Все", StringComparison.Ordinal)
                && !string.Equals(run.Status.ToString(), StatusFilter, StringComparison.Ordinal))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                string haystack = (run.RobotName ?? string.Empty) + " " + (run.RunId ?? string.Empty) + " " + (run.ScheduleName ?? string.Empty);

                if (haystack.IndexOf(SearchText, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static string ReadLogTail(RunRecord run)
        {
            if (run == null || string.IsNullOrWhiteSpace(run.LogPath) || !File.Exists(run.LogPath))
            {
                return "—";
            }

            try
            {
                string[] lines = File.ReadAllLines(run.LogPath);
                int take = Math.Min(20, lines.Length);

                return take == 0 ? "—" : string.Join(Environment.NewLine, lines.Skip(lines.Length - take));
            }
            catch
            {
                return "не удалось прочитать лог";
            }
        }
    }
}