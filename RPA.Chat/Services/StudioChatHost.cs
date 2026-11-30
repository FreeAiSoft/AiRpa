using System;
using Agent.Core.Checkpoints;
using Agent.Core.Contracts;
using Agent.Models;
using Agent.Toolkit.Wpf.Controls;

namespace RPA.Chat.Services
{
    /// <summary>
    /// Хост чата студии. Больше не реализует агентский цикл вручную: цикл, стриминг, cancel/resume,
    /// compaction и переключение диалогов наследуются от <see cref="ChatHostBase"/> / <c>ChatAgentSession</c>.
    /// Студия отдаёт только <see cref="StudioRuntimeProvider"/> (как собрать раннер) и
    /// <see cref="StudioChatHostActions"/> (доменные действия коммита/сборки/роботов).
    /// </summary>
    public sealed class StudioChatHost : ChatHostBase
    {
        private readonly IChatHostActions _hostActions;

        public StudioChatHost(
            ChatModel model,
            IAgentRuntimeProvider runtimeProvider,
            IChatHostActions hostActions,
            IAgentLogger logger = null,
            ICheckpointHostIntegration checkpointIntegration = null)
            : base(model, runtimeProvider, logger, checkpointIntegration)
        {
            _hostActions = hostActions ?? throw new ArgumentNullException(nameof(hostActions));
        }

        protected override IChatHostActions HostActions => _hostActions;
    }
}
