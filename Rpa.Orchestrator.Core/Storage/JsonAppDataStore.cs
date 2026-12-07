using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Rpa.Orchestrator.Core.Storage
{
    /// <summary>
    /// JSON-хранилище в каталоге приложения: атомарная запись через <c>*.tmp</c> + <c>File.Replace</c>.
    /// <para>
    /// Сериализатор — <see cref="DataContractJsonSerializer"/>: он нативно пишет
    /// <see cref="DateTimeOffset"/> в ISO-8601 со смещением и корректно восстанавливает его при чтении,
    /// чего не делает <c>JavaScriptSerializer</c>. Это требование §9.0 (временные метки — <c>DateTimeOffset</c>,
    /// round-trip без потерь).
    /// </para>
    /// </summary>
    public sealed class JsonAppDataStore : IAppDataStore
    {
        private readonly string _baseDirectory;

        public JsonAppDataStore(string baseDirectory)
        {
            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                throw new ArgumentException("Базовый каталог хранилища не указан.", nameof(baseDirectory));
            }

            _baseDirectory = Path.GetFullPath(baseDirectory);
        }

        public string BaseDirectory
        {
            get { return _baseDirectory; }
        }

        public T Load<T>(string fileName) where T : new()
        {
            string full = Path.Combine(_baseDirectory, fileName);

            if (!File.Exists(full))
            {
                return new T();
            }

            string json = File.ReadAllText(full, Encoding.UTF8);

            var serializer = new DataContractJsonSerializer(typeof(T));

            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return (T)serializer.ReadObject(stream);
            }
        }

        public void Save<T>(string fileName, T value)
        {
            string full = Path.Combine(_baseDirectory, fileName);
            string tmp = full + ".tmp";

            try
            {
                Directory.CreateDirectory(_baseDirectory);

                string json;

                var serializer = new DataContractJsonSerializer(typeof(T));

                using (var stream = new MemoryStream())
                {
                    serializer.WriteObject(stream, value);
                    json = Encoding.UTF8.GetString(stream.ToArray());
                }

                File.WriteAllText(tmp, json, new UTF8Encoding(false));

                if (File.Exists(full))
                {
                    File.Replace(tmp, full, null);
                }
                else
                {
                    File.Move(tmp, full);
                }
            }
            catch
            {
                if (File.Exists(tmp))
                {
                    try
                    {
                        File.Delete(tmp);
                    }
                    catch
                    {
                        // Не удалось убрать временный файл — исходное исключение важнее.
                    }
                }

                throw;
            }
        }
    }
}
