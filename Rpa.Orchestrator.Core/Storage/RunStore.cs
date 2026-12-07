using System.Collections.Generic;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>Обёртка над <c>runs.json</c> (append-журнал прогонов).</summary>
    public sealed class RunStore
    {
        private const string FileName = "runs.json";
        private readonly IAppDataStore _store;

        public RunStore(IAppDataStore store)
        {
            _store = store;
        }

        public IReadOnlyList<RunRecord> GetAll()
        {
            return _store.Load<RunsFile>(FileName).Runs;
        }

        public void Save(IEnumerable<RunRecord> runs)
        {
            var file = new RunsFile();

            if (runs != null)
            {
                file.Runs.AddRange(runs);
            }

            _store.Save(FileName, file);
        }
    }
}
