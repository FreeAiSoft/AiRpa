using System.Collections.Generic;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>Обёртка над <c>schedules.json</c>.</summary>
    public sealed class ScheduleStore
    {
        private const string FileName = "schedules.json";
        private readonly IAppDataStore _store;

        public ScheduleStore(IAppDataStore store)
        {
            _store = store;
        }

        public IReadOnlyList<Schedule> GetAll()
        {
            return _store.Load<SchedulesFile>(FileName).Schedules;
        }

        public void Save(IEnumerable<Schedule> schedules)
        {
            var file = new SchedulesFile();

            if (schedules != null)
            {
                file.Schedules.AddRange(schedules);
            }

            _store.Save(FileName, file);
        }
    }
}
