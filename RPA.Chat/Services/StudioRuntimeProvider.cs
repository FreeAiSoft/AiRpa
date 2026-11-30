using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Agent.Core.Context;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;
using Agent.Models;
using RPA.Chat.Services.AgentTools;
using RPA.Shared.Models;
using SharedAgentPromptBuilder = RPA.Shared.AgentTools.AgentPromptBuilder;
using SharedAgentToolRegistry = RPA.Shared.AgentTools.AgentToolRegistry;
using SharedIAgentTool = RPA.Shared.AgentTools.IAgentTool;
using ToolkitAgentRunner = Agent.Core.AgentTools.AgentRunner;
using ToolkitAgentTool = Agent.Core.AgentTools.AgentTool;
using ToolkitAgentToolRegistry = Agent.Core.AgentTools.AgentToolRegistry;

namespace RPA.Chat.Services
{
    /// <summary>
    /// Собирает <see cref="ToolkitAgentRunner"/> для тулкитового цикла (<c>ChatAgentSession</c>).
    /// Рантайм-провайдер владеет AI-провайдером, реестром RPA-инструментов, бюджетом, правами и
    /// системным промптом; агентский цикл и стриминг остаются в <see cref="Agent.Toolkit.Wpf.Controls.ChatHostBase"/>.
    /// </summary>
    public sealed class StudioRuntimeProvider : IAgentRuntimeProvider
    {
        private readonly Func<SettingsData> _settingsProvider;
        private readonly ChatModel _model;

        private readonly Dispatcher _dispatcher;

        private IAiProvider _ai;
        private SharedAgentToolRegistry _sharedRegistry;
        private ToolkitAgentToolRegistry _toolkitRegistry;

        public StudioRuntimeProvider(Func<SettingsData> settingsProvider, ChatModel model)
        {
            _settingsProvider = settingsProvider ?? throw new ArgumentNullException(nameof(settingsProvider));
            _model = model ?? throw new ArgumentNullException(nameof(model));

            _dispatcher = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        }

        public ToolkitAgentRunner CreateRunner()
        {
            var settings = _settingsProvider() ?? new SettingsData();
            RpaAgentOptions.Load();

            UnhookAiNotifiers();
            _ai = AiProviderFactory.Create(settings);
            HookAiNotifiers();

            _sharedRegistry = BuildToolRegistry(settings);
            ApplyDisabledTools(_sharedRegistry, settings);

            var toolCallingMode = string.Equals(settings.ToolCallingMode, "Native", StringComparison.OrdinalIgnoreCase)
                ? ToolCallingMode.Native
                : ToolCallingMode.JsonChat;
            var allowed = AgentPermissionsPolicy.Resolve(settings);
            var allowedWays = WorkflowWritePolicy.Resolve(settings);

            _toolkitRegistry = ConvertRegistry(_sharedRegistry, allowedWays);

            var runner = new ToolkitAgentRunner(
                _ai,
                _toolkitRegistry,
                mode => SharedAgentPromptBuilder.Build(
                    mode,
                    _sharedRegistry,
                    toolCallingMode,
                    allowed,
                    allowedWays,
                    settings.UserName,
                    settings.AddressByName,
                    ParseMemoryBankMode(settings)),
                BuildContextBudget(settings),
                compactSystemPrompt: null,
                toolCallingMode: toolCallingMode,
                allowedPermissions: allowed,
                approvalGate: null);

            runner.ToolExecuted += OnToolExecuted;
            runner.ContextCompacted += OnContextCompacted;
            runner.RetryOccurred += OnRetryOccurred;
            return runner;
        }

        public ContextBudget Budget => BuildContextBudget(_settingsProvider() ?? new SettingsData());

        public string CompactSystemPrompt => Agent.Core.Services.PromptDefaults.AgentCompactSystemPrompt;

        private SharedAgentToolRegistry BuildToolRegistry(SettingsData settings)
        {
            var factory = new AgentToolFactory(
                _ai,
                () => ChatEnvironment.SolutionPathProvider?.Invoke() ?? string.Empty,
                ChatEnvironment.DocumentService,
                new MsBuildFeedbackService(() => ChatEnvironment.SolutionPathProvider?.Invoke() ?? string.Empty),
                AskQuestionAsync,
                RunSubAgentAsync,
                settings.AllowSubagents,
                settings.SubagentMaxDepth);
            return factory.CreateRegistry();
        }

        private static ToolkitAgentToolRegistry ConvertRegistry(SharedAgentToolRegistry sharedRegistry, WorkflowWriteWay allowedWays)
        {
            var toolkit = new ToolkitAgentToolRegistry();

            // Act + все права + маска способов дают полный набор инструментов с учётом
            // галочек RpaAgentOptions; способ написания WF фильтруется здесь, потому что
            // тулкитовый реестр не знает про WorkflowWriteWay.
            foreach (SharedIAgentTool tool in sharedRegistry.ForMode(AgentMode.Act, AgentPermissions.All, allowedWays))
            {
                toolkit.Register(new ToolkitAgentTool(
                    tool.Name,
                    tool.Description,
                    tool.ParametersSchema,
                    tool.Mutates,
                    (args, ct) => tool.ExecuteAsync(args, ct),
                    (args, ct) => tool.GetDisplayResultAsync(args, ct),
                    tool.Permission,
                    tool.CompletesRun));
            }

            return toolkit;
        }

        private static void ApplyDisabledTools(SharedAgentToolRegistry registry, SettingsData settings)
        {
            var disabled = settings?.DisabledAgentTools;
            if (disabled == null || registry == null)
                return;

            foreach (var name in disabled)
                registry.Disable(name);
        }

        // ------------------------------------------------------------------
        // Questions / sub-agents (используются инструментами AgentToolFactory)
        // ------------------------------------------------------------------

        private async Task<string> AskQuestionAsync(string question, IReadOnlyList<string> options, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var payload = new QuestionPayload
            {
                Question = question,
                Options = options ?? new List<string>()
            };

            Action addQuestion = () =>
            {
                PropertyChangedEventHandler handler = null;
                handler = (s, e) =>
                {
                    if (e.PropertyName == nameof(QuestionPayload.Answer) && !string.IsNullOrEmpty(payload.Answer))
                    {
                        payload.PropertyChanged -= handler;
                        tcs.TrySetResult(payload.Answer);
                    }
                };

                payload.PropertyChanged += handler;
                _model.Messages.Add(new ChatMessage
                {
                    Kind = ChatMessageKind.Question,
                    Payload = payload
                });

                if (!string.IsNullOrEmpty(payload.Answer))
                {
                    payload.PropertyChanged -= handler;
                    tcs.TrySetResult(payload.Answer);
                }
            };

            if (_dispatcher == null || _dispatcher.CheckAccess())
                addQuestion();
            else
                _dispatcher.BeginInvoke(addQuestion);

            using (ct.Register(() => tcs.TrySetCanceled(ct)))
            {
                return await tcs.Task.ConfigureAwait(false);
            }
        }

        private async Task<string> RunSubAgentAsync(string systemPrompt, string task, CancellationToken ct)
        {
            var registry = _toolkitRegistry;
            if (registry == null)
                return "spawn_agent unavailable: the tool registry is not initialized.";

            var settings = _settingsProvider() ?? new SettingsData();
            var toolCallingMode = string.Equals(settings.ToolCallingMode, "Native", StringComparison.OrdinalIgnoreCase)
                ? ToolCallingMode.Native
                : ToolCallingMode.JsonChat;
            var allowed = AgentPermissionsPolicy.Resolve(settings);
            var allowedWays = WorkflowWritePolicy.Resolve(settings);
            var budget = BuildSubAgentBudget(settings);

            var item = new SubagentStatusItem { Prompt = task };
            AppendMessage(new ChatMessage
            {
                Kind = ChatMessageKind.Subagent,
                Payload = new SubagentPayload { Item = item },
                Mode = _model.Mode.ToString()
            });
            item.Status = "running";

            var runner = new ToolkitAgentRunner(
                _ai,
                registry,
                mode => SharedAgentPromptBuilder.Build(
                    mode,
                    _sharedRegistry,
                    toolCallingMode,
                    allowed,
                    allowedWays,
                    settings.UserName,
                    settings.AddressByName,
                    ParseMemoryBankMode(settings)),
                budget,
                compactSystemPrompt: null,
                toolCallingMode: toolCallingMode,
                allowedPermissions: allowed,
                approvalGate: null);

            runner.ToolExecuted += (s, e) =>
            {
                var latest = string.IsNullOrWhiteSpace(e.DisplayResult)
                    ? (e.ToolName ?? "")
                    : (e.ToolName ?? "") + ": " + e.DisplayResult;
                item.ToolCalls += 1;
                item.LatestToolCall = latest;
            };

            try
            {
                var result = await runner.RunAsync(Array.Empty<ChatMessageData>(), task, _model.Mode, budget, ct);
                var finalText = result?.FinalText ?? "";
                item.Status = "completed";
                item.Result = finalText;
                return finalText;
            }
            catch (OperationCanceledException)
            {
                item.Status = "cancelled";
                return "Sub-agent cancelled.";
            }
            catch (Exception ex)
            {
                item.Status = "failed";
                item.Error = ex.Message;
                return "Sub-agent failed: " + ex.Message;
            }
        }

        // ------------------------------------------------------------------
        // Runner / provider events
        // ------------------------------------------------------------------

        private void OnToolExecuted(object sender, Agent.Core.AgentTools.AgentToolCall e)
        {
            ChatLog.Info("Agent tool executed: " + (e.ToolName ?? "") + (e.Blocked ? " (blocked)" : ""));
        }

        private void OnContextCompacted(object sender, EventArgs e)
        {
            AppendMessage(new ChatMessage
            {
                Kind = ChatMessageKind.Compaction,
                Text = "Context compacted (summarized) to fit the context window."
            });
        }

        private void OnRetryOccurred(object sender, Agent.Core.AgentTools.AgentRetryArgs e)
        {
            ChatLog.Warn("Agent retry: " + (e.Kind ?? "") + " attempt " + e.Attempt + "/" + e.AttemptLimit + " - " + (e.Detail ?? ""));
        }

        private void HookAiNotifiers()
        {
            if (_ai is IMessageNotifier m) m.MessageSent += OnAiMessageSent;
            if (_ai is IRetryNotifier r) r.RetryAttempt += OnRetryAttempt;
            if (_ai is IPromptNotifier p) p.PromptAssembled += OnPromptAssembled;
        }

        private void UnhookAiNotifiers()
        {
            if (_ai is IMessageNotifier m) m.MessageSent -= OnAiMessageSent;
            if (_ai is IRetryNotifier r) r.RetryAttempt -= OnRetryAttempt;
            if (_ai is IPromptNotifier p) p.PromptAssembled -= OnPromptAssembled;
        }

        private void OnAiMessageSent(object sender, AiMessageEventArgs e)
        {
            ChatLog.Info("AI message sent (" + (e?.Role ?? "") + "): " + (e?.Content ?? "").Length + " chars.");
        }

        private void OnRetryAttempt(object sender, RetryAttemptEventArgs e)
        {
            ChatLog.Warn("Provider retry attempt " + (e?.Attempt ?? 0) + " (status " + (e?.StatusCode?.ToString() ?? "n/a") + ").");
        }

        private void OnPromptAssembled(object sender, PromptAssembledEventArgs e)
        {
            var system = e.SystemPrompt ?? "";
            var roles = string.Join(",", (e.Messages ?? new List<ChatMessageData>()).Select(m => m?.Role ?? "?"));
            ChatLog.Info("[cache-diag] prompt: sha256=" + ComputeSha256(system) +
                ", systemLen=" + system.Length +
                ", messages=[" + roles + "]");
        }

        private static string ComputeSha256(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";

            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (var b in bytes)
                    sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        // ------------------------------------------------------------------
        // Settings / budget
        // ------------------------------------------------------------------

        private ContextBudget BuildContextBudget(SettingsData settings)
        {
            return new ContextBudget
            {
                ContextWindowSize = settings.ContextWindowSize > 0 ? settings.ContextWindowSize : 409600,
                CompactThresholdFraction = settings.CompactThreshold,
                ReserveFraction = settings.ReserveFraction,
                KeepRecentMessages = settings.KeepRecentMessages,
                ToolResultMaxChars = settings.ToolResultMaxChars,
                UseToolRole = settings.UseToolRole,
                MaxIterations = settings.MaxIterations,
                AutoCompact = settings.AutoCompact
            };
        }

        private ContextBudget BuildSubAgentBudget(SettingsData settings)
        {
            var budget = BuildContextBudget(settings);
            budget.MaxIterations = settings.SubagentMaxIterations > 0 ? settings.SubagentMaxIterations : 4;
            budget.AutoCompact = false;
            return budget;
        }

        private static MemoryBankMode ParseMemoryBankMode(SettingsData settings)
        {
            var value = settings?.MemoryBankMode;
            if (string.Equals(value, "Tool", StringComparison.OrdinalIgnoreCase)) return MemoryBankMode.Tool;
            if (string.Equals(value, "Convention", StringComparison.OrdinalIgnoreCase)) return MemoryBankMode.Convention;
            return MemoryBankMode.Disabled;
        }

        // ------------------------------------------------------------------
        // Message appenders
        // ------------------------------------------------------------------

        private void AppendMessage(ChatMessage message)
        {
            RunOnUi(() => _model.AppendMessage(message));
        }

        private void RunOnUi(Action action)
        {
            if (_dispatcher == null || _dispatcher.CheckAccess())
            {
                action();
                return;
            }

            _dispatcher.BeginInvoke(action);
        }
    }
}
