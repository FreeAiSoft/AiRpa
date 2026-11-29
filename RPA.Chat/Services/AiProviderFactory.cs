using System;
using Agent.Core.Contracts;
using Agent.Core.Models;
using RPA.Shared.Models;
using Agent.Core.Services;
using RPA.Shared.Services;

namespace RPA.Chat.Services
{
    /// <summary>Creates an AI provider from settings through the toolkit's single public factory.</summary>
    public static class AiProviderFactory
    {
        public static IAiProvider Create(SettingsData settings)
        {
            // В AgentToolkit 1.23+ конкретные провайдеры (StubAiProvider, OpenAiCompatibleProvider,
            // AnthropicProvider) и их options стали internal; единственная публичная и стабильная
            // точка входа — фабрика тулкита. Своя сборка провайдера здесь больше не нужна.
            return Agent.Core.Services.AiProviderFactory.Create(settings);
        }
    }
}