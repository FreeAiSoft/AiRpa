using System;

using System.Collections.Generic;


using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Services
{
    /// <summary>Контракт FIFO-очереди запусков: постановка, извлечение и отмена ожидающего элемента.</summary>
    public interface IRunQueue
    {
        void Enqueue(QueueItem item);

        bool TryDequeue(out QueueItem item);

        bool Remove(string runId);

        int Count { get; }

        IReadOnlyList<QueueItem> Snapshot();


        event Action<QueueItem> ItemEnqueued;
    }
}