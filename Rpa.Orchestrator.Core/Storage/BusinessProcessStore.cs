using System.Collections.Generic;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>Обёртка над <c>businessProcesses.json</c>.</summary>
    public sealed class BusinessProcessStore
    {
        private const string FileName = "businessProcesses.json";
        private readonly IAppDataStore _store;

        public BusinessProcessStore(IAppDataStore store)
        {
            _store = store;
        }

        public IReadOnlyList<BusinessProcess> GetAll()
        {
            return _store.Load<BusinessProcessesFile>(FileName).BusinessProcesses;
        }

        public void Save(IEnumerable<BusinessProcess> processes)
        {
            var file = new BusinessProcessesFile();

            if (processes != null)
            {
                file.BusinessProcesses.AddRange(processes);
            }

            _store.Save(FileName, file);
        }
    }
}
