using System;
using System.Collections.Generic;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Services
{
    /// <summary>Потокобезопасная FIFO-очередь запусков.</summary>
    public sealed class RunQueue : IRunQueue
    {
        private readonly Queue<QueueItem> _items = new Queue<QueueItem>();
        private readonly object _sync = new object();

        public event Action<QueueItem> ItemEnqueued;

        public void Enqueue(QueueItem item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            lock (_sync)
            {
                _items.Enqueue(item);
            }

            ItemEnqueued?.Invoke(item);
        }

        public bool TryDequeue(out QueueItem item)
        {
            lock (_sync)
            {
                if (_items.Count == 0)
                {
                    item = null;
                    return false;
                }

                item = _items.Dequeue();
                return true;
            }
        }

        public bool Remove(string runId)
        {
            lock (_sync)
            {
                bool removed = false;
                var remaining = new Queue<QueueItem>(_items.Count);

                while (_items.Count > 0)
                {
                    QueueItem current = _items.Dequeue();

                    if (!removed && string.Equals(current.RunId, runId, StringComparison.Ordinal))
                    {
                        removed = true;
                    }
                    else
                    {
                        remaining.Enqueue(current);
                    }
                }

                while (remaining.Count > 0)
                {
                    _items.Enqueue(remaining.Dequeue());
                }

                return removed;
            }
        }

        public int Count
        {
            get
            {
                lock (_sync)
                {
                    return _items.Count;
                }
            }
        }

        public IReadOnlyList<QueueItem> Snapshot()
        {
            lock (_sync)
            {
                return _items.ToArray();
            }
        }

    }
}