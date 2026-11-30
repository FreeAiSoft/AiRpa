using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Agent.Core.Models;
using Agent.Toolkit.Wpf.Controls;
using RPA.Shared.Models;
using RPA.Chat.Services;

namespace RPA.Chat.Views
{
    /// <summary>
    /// Тонкий адаптер над <see cref="AgentChatControl"/>: drop-in контрол тулкита собирает вкладки
    /// Chat/Settings, модели и хранилища, а студия кладёт в док именно этот контрол. Внешний API
    /// (<see cref="Theme"/>, <see cref="IsDarkTheme"/>, <see cref="ThemeApplying"/>,
    /// <see cref="ThemeChanged"/>, <see cref="SendPromptAsync"/>) сохранён для совместимости с
    /// привязками MainView и стражами темы.
    /// </summary>
    public partial class ChatHostView : UserControl, INotifyPropertyChanged
    {
        private readonly AgentChatControl _chatControl;
        private readonly ChatSettingsStore _settingsStore;
        private readonly ChatSecretsStore _secretsStore;
        private StudioChatHost _host;
        private StudioRuntimeProvider _runtimeProvider;
        private StudioChatHostActions _hostActions;

        public ChatHostView()
        {
            InitializeComponent();

            _settingsStore = new ChatSettingsStore();
            _secretsStore = new ChatSecretsStore();

            _chatControl = new AgentChatControl
            {
                AppDataDirectory = ChatPaths.DataDirectory,
                // AgentChatControl не имеет шва ISecretsStore, поэтому разделение ключа вынесено
                // в StudioSettingsStore (Load подставляет секрет, Save выносит его обратно).
                SettingsStore = new StudioSettingsStore(_settingsStore, _secretsStore),
                HistoryStore = new ChatHistoryStore(),
                UiStateStore = new UiStateStore(),
                Logger = ChatLogLogger.Instance
            };

            _chatControl.Run();

            var settingsModel = _chatControl.SettingsModel;
            // Тема принадлежит студии (режим Auto): SettingsControl не должен переключать её сам.
            settingsModel.ThemeMode = "Auto";

            var model = _chatControl.Model;

            _runtimeProvider = new StudioRuntimeProvider(
                () => settingsModel.ToSettingsData(),
                model);

            _hostActions = new StudioChatHostActions(
                () => ChatEnvironment.SolutionPathProvider?.Invoke() ?? string.Empty,
                text => _chatControl.ChatPanel.AppendChat(text),
                text => _chatControl.ChatPanel.AppendExtensionError(text),
                prompt => SendPromptAsync(prompt));

            _host = new StudioChatHost(model, _runtimeProvider, _hostActions, ChatLogLogger.Instance);

            _chatControl.ChatPanel.Host = _host;
            _chatControl.ChatPanel.HostActions = _hostActions;
            settingsModel.SettingsSaved += OnSettingsSaved;

            Root.Children.Add(_chatControl);

            RestoreUiState();
        }

        public StudioChatHost Host => _host;

        public ChatControl ChatControl => _chatControl?.ChatPanel;

        /// <summary>
        /// Тема продукта (единственный источник истины — канонические настройки
        /// <see cref="Agent.Core.Services.SettingsData.BaseTheme"/>).
        /// </summary>
        public StudioTheme Theme
        {
            get => StudioThemes.Parse(_chatControl?.SettingsModel?.BaseTheme, StudioTheme.Dark);
            set
            {
                var settingsModel = _chatControl?.SettingsModel;
                if (settingsModel == null || Theme == value)
                    return;

                // Сначала хост студии пересобирает палитру Studio.* и транслирует её в Theme.*
                // (AgentThemeManager.Apply); встроенные контролы читают Theme.* через DynamicResource.
                ThemeApplying?.Invoke(value);
                settingsModel.BaseTheme = value.ToName();
                settingsModel.SaveSettingsCommand();
                OnPropertyChanged(nameof(Theme));
                OnPropertyChanged(nameof(IsDarkTheme));
                ThemeChanged?.Invoke();
            }
        }

        /// <summary>Проекция <see cref="Theme"/> для двухпозиционного тумблера в заголовке студии.</summary>
        public bool IsDarkTheme
        {
            get => Theme == StudioTheme.Dark;
            set => Theme = value ? StudioTheme.Dark : StudioTheme.Light;
        }

        /// <summary>Вызывается перед сменой темы: хост студии применяет Studio.* + Theme.*.</summary>
        public Action<StudioTheme> ThemeApplying { get; set; }

        /// <summary>Вызывается после сохранения темы.</summary>
        public event Action ThemeChanged;

        /// <summary>Отправляет готовый промпт в чат (используется студией для «отправить ошибку дизайнера»).</summary>
        public async Task SendPromptAsync(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                return;

            _chatControl.ChatPanel.EnsureChatReadyToReceive();
            await _host.SendChatAsync(prompt, Array.Empty<ChatAttachment>());
        }

        private void OnSettingsSaved(object sender, EventArgs e)
        {
            // После сохранения настроек пересобираем раннер, чтобы новый провайдер/протокол/права
            // применились на следующем ходе агента.
            _host.RebuildRuntime();
        }

        private void RestoreUiState()
        {
            var chat = _chatControl.ChatPanel;
            var model = _chatControl.Model;

            chat.RestoringUiState = true;
            try
            {
                var state = model.LoadUiState();
                model.RestoreMode(state.AgentMode);

                if (state.ChatViewMode == ChatViewMode.History)
                {
                    chat.ShowHistoryView();
                }
                else
                {
                    var toOpen = model.ResolveConversationToOpen(state.LastConversationId);
                    if (toOpen != null)
                        model.OpenConversation(toOpen.Id, markDirty: false);
                    else
                        model.StartNewChat(markDirty: false);

                    chat.ShowConversationView();
                }
            }
            finally
            {
                chat.RestoringUiState = false;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
