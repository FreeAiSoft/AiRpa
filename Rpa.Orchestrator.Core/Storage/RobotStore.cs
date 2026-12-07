using System.Collections.Generic;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>Обёртка над <c>robots.json</c>.</summary>
    public sealed class RobotStore
    {
        private const string FileName = "robots.json";
        private readonly IAppDataStore _store;

        public RobotStore(IAppDataStore store)
        {
            _store = store;
        }

        public IReadOnlyList<RobotDefinition> GetAll()
        {
            return _store.Load<RobotsFile>(FileName).Robots;
        }

        public void Save(IEnumerable<RobotDefinition> robots)
        {
            var file = new RobotsFile();

            if (robots != null)
            {
                file.Robots.AddRange(robots);
            }

            _store.Save(FileName, file);
        }
    }
}
