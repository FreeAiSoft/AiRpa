using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>Обёртка над <c>settings.json</c>.</summary>
    public sealed class SettingsStore
    {
        private const string FileName = "settings.json";
        private readonly IAppDataStore _store;

        public SettingsStore(IAppDataStore store)
        {
            _store = store;
        }

        public OrchestratorSettings Get()
        {
            return _store.Load<OrchestratorSettings>(FileName);
        }

        public void Save(OrchestratorSettings settings)
        {
            _store.Save(FileName, settings ?? new OrchestratorSettings());
        }
    }
}
