using System.Collections.Generic;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>Обёртка над <c>queue.json</c>.</summary>
    public sealed class QueueStore
    {
        private const string FileName = "queue.json";
        private readonly IAppDataStore _store;

        public QueueStore(IAppDataStore store)
        {
            _store = store;
        }

        public IReadOnlyList<QueueItem> GetAll()
        {
            return _store.Load<QueueFile>(FileName).Queue;
        }

        public void Save(IEnumerable<QueueItem> queue)
        {
            var file = new QueueFile();

            if (queue != null)
            {
                file.Queue.AddRange(queue);
            }

            _store.Save(FileName, file);
        }
    }
}
