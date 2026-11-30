using System;
using Agent.Core.Contracts;
using Agent.Core.Services;

namespace RPA.Chat.Services
{
    /// <summary>
    /// Склеивает канонический <see cref="ISettingsStore"/> студии с отдельным хранилищем API-ключа.
    /// <para>
    /// <see cref="Agent.Toolkit.Wpf.Controls.AgentChatControl"/> принимает только <see cref="ISettingsStore"/>
    /// и не имеет шва <see cref="ISecretsStore"/>, поэтому разделение секрета перенесено сюда:
    /// <see cref="Load"/> подставляет ключ из secrets-стора, а <see cref="Save"/> выносит ключ обратно
    /// в secrets-стор и очищает его в каноническом файле настроек (поведение старого ChatHostView).
    /// </para>
    /// </summary>
    public sealed class StudioSettingsStore : ISettingsStore
    {
        private readonly ISettingsStore _inner;
        private readonly ISecretsStore _secrets;

        public StudioSettingsStore(ISettingsStore inner, ISecretsStore secrets)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _secrets = secrets;
        }

        public SettingsData Load()
        {
            var data = _inner.Load() ?? new SettingsData();
            var secret = _secrets?.LoadApiKey();
            if (!string.IsNullOrEmpty(secret))
                data.ApiKey = secret;
            return data;
        }

        public void Save(SettingsData settings)
        {
            if (settings == null)
                return;

            if (_secrets != null)
            {
                var key = settings.ApiKey ?? string.Empty;
                if (string.IsNullOrEmpty(key))
                    _secrets.ClearApiKey();
                else
                    _secrets.SaveApiKey(key);

                // Секрет не должен попадать в chat_settings.json.
                settings.ApiKey = string.Empty;
            }

            _inner.Save(settings);
        }
    }
}
