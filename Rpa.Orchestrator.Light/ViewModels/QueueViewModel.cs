using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Services;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>Ожидающие запуски: просмотр очереди, удаление/отмена.</summary>
    public sealed class QueueViewModel : ObservableObject
    {
        private readonly RunQueue _queue;
        private readonly RunStore _runStore;
        private QueueItem _selectedItem;

        public QueueViewModel(RunQueue queue, RunStore runStore)
        {
            _queue = queue;
            _runStore = runStore;

            RefreshCommand = new RelayCommand(Refresh);
            RemoveCommand = new RelayCommand(Remove, () => SelectedItem != null);
        }

        public ObservableCollection<QueueItem> Items { get; } = new ObservableCollection<QueueItem>();

        public QueueItem SelectedItem
        {
            get { return _selectedItem; }
            set
            {
                if (Set(ref _selectedItem, value))
                {
                    RemoveCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public RelayCommand RefreshCommand { get; }

        public RelayCommand RemoveCommand { get; }

        public void Refresh()
        {
            Items.Clear();

            foreach (QueueItem item in _queue.Snapshot().OrderBy(i => i.EnqueuedAt))
            {
                Items.Add(item);
            }
        }

        private void Remove()
        {
            if (SelectedItem == null)
            {
                return;
            }

            string runId = SelectedItem.RunId;
            _queue.Remove(runId);

            List<RunRecord> runs = new List<RunRecord>(_runStore.GetAll());
            RunRecord run = runs.FirstOrDefault(r => string.Equals(r.RunId, runId, StringComparison.Ordinal));

            if (run != null && run.Status == RunStatus.Queued)
            {
                run.Status = RunStatus.Cancelled;
                run.FinishedAt = DateTimeOffset.UtcNow;
                run.ErrorText = "отменён в очереди";
                _runStore.Save(runs);
            }

            Refresh();
        }
    }
}