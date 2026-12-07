namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>Абстракция локального JSON-хранилища (подменяется в тестах временным каталогом).</summary>
    public interface IAppDataStore
    {
        string BaseDirectory { get; }

        T Load<T>(string fileName) where T : new();

        void Save<T>(string fileName, T value);
    }
}
