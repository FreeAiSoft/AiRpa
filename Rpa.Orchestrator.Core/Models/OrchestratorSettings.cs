using System.Runtime.Serialization;

namespace Rpa.Orchestrator.Core.Models
{
    /// <summary>Настройки оркестратора (<c>settings.json</c>).</summary>
    [DataContract]
    public sealed class OrchestratorSettings
    {
        [DataMember(Name = "runnerPath")]
        public string RunnerPath { get; set; }

        [DataMember(Name = "maxParallelRuns")]
        public int MaxParallelRuns { get; set; }

        [DataMember(Name = "packageCacheRoot")]
        public string PackageCacheRoot { get; set; }

        [DataMember(Name = "defaultTimeoutSeconds")]
        public int DefaultTimeoutSeconds { get; set; }

        public OrchestratorSettings()
        {
            MaxParallelRuns = 1;
            DefaultTimeoutSeconds = 300;
        }
    }
}
