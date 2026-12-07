using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Storage;

namespace Rpa.Orchestrator.Light.ViewModels
{
    /// <summary>Настройки оркестратора: путь к раннеру, параллельность, кэш, таймаут.</summary>
    public sealed class SettingsViewModel : ObservableObject
    {
        private readonly SettingsStore _settingsStore;
        private string _runnerPath;
        private int _maxParallelRuns;
        private string _packageCacheRoot;
        private int _defaultTimeoutSeconds;

        public SettingsViewModel(SettingsStore settingsStore)
        {
            _settingsStore = settingsStore;
            SaveCommand = new RelayCommand(Save);
            Load();
        }

        public string RunnerPath
        {
            get { return _runnerPath; }
            set { Set(ref _runnerPath, value); }
        }

        public int MaxParallelRuns
        {
            get { return _maxParallelRuns; }
            set { Set(ref _maxParallelRuns, value); }
        }

        public string PackageCacheRoot
        {
            get { return _packageCacheRoot; }
            set { Set(ref _packageCacheRoot, value); }
        }

        public int DefaultTimeoutSeconds
        {
            get { return _defaultTimeoutSeconds; }
            set { Set(ref _defaultTimeoutSeconds, value); }
        }

        public RelayCommand SaveCommand { get; }

        public void Save()
        {
            _settingsStore.Save(new OrchestratorSettings
            {
                RunnerPath = RunnerPath,
                MaxParallelRuns = MaxParallelRuns <= 0 ? 1 : MaxParallelRuns,
                PackageCacheRoot = PackageCacheRoot,
                DefaultTimeoutSeconds = DefaultTimeoutSeconds <= 0 ? 300 : DefaultTimeoutSeconds
            });
        }

        private void Load()
        {
            OrchestratorSettings settings = _settingsStore.Get();
            RunnerPath = settings.RunnerPath ?? string.Empty;
            MaxParallelRuns = settings.MaxParallelRuns;
            PackageCacheRoot = settings.PackageCacheRoot ?? string.Empty;
            DefaultTimeoutSeconds = settings.DefaultTimeoutSeconds;
        }
    }
}