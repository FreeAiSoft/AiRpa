using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Services;

namespace RPA.Chat.Services
{
    /// <summary>
    /// Доменные действия студии для тулкита (<see cref="IChatHostActions"/>): коммит, ошибки сборки,
    /// создание робота и сброс чекпоинтов. Агентский цикл сюда не входит — им владеет
    /// <see cref="Agent.Toolkit.Wpf.Controls.ChatHostBase"/> через <c>ChatAgentSession</c>.
    /// </summary>
    public sealed class StudioChatHostActions : IChatHostActions
    {
        private const int ErrorContextLines = 15;
        private const int MaxErrorsWithContext = 10;

        private readonly Func<string> _getSolutionDirectory;
        private readonly Action<string> _appendNotice;
        private readonly Action<string> _appendError;
        private readonly Func<string, Task> _sendPromptAsync;
        private readonly IBuildFeedbackService _buildFeedback;
        private readonly GitService _git = new GitService();

        public StudioChatHostActions(
            Func<string> getSolutionDirectory,
            Action<string> appendNotice,
            Action<string> appendError,
            Func<string, Task> sendPromptAsync)
        {
            _getSolutionDirectory = getSolutionDirectory ?? throw new ArgumentNullException(nameof(getSolutionDirectory));
            _appendNotice = appendNotice;
            _appendError = appendError;
            _sendPromptAsync = sendPromptAsync ?? throw new ArgumentNullException(nameof(sendPromptAsync));
            _buildFeedback = new MsBuildFeedbackService(_getSolutionDirectory);
        }

        public void OpenCommitControl()
        {
            var solutionDir = _getSolutionDirectory();
            if (string.IsNullOrWhiteSpace(solutionDir))
            {
                _appendNotice?.Invoke("Commit is unavailable: no open solution.");
                return;
            }

            _ = CheckCommitBranchAndNotifyAsync(solutionDir);
        }

        public void OpenCreateRobot()
        {
            _appendNotice?.Invoke("Create robot: use the create_robot tool or the studio project commands.");
        }

        public async void SendBuildErrors()
        {
            await SendErrorsAsync();
        }

        public void OnAgentToolsRebuilt()
        {
            // Рантайм пересобирается StudioRuntimeProvider по запросу; отдельного уведомления студии не нужно.
        }

        public void ResetCheckpointState()
        {
            // Студия не владеет чекпоинт-контроллером тулкита; состояние сбрасывает ChatAgentSession.
        }

        public Task RehydrateCheckpointAsync(string conversationId)
        {
            // Метаданные чекпоинтов студия не хранит; восстановление отдано тулкиту.
            return Task.CompletedTask;
        }

        public void OnConversationRemoved()
        {
            // ChatAgentSession уже сбрасывает resume-снимок и состояние запуска.
        }

        private async Task SendErrorsAsync()
        {
            try
            {
                var errors = await _buildFeedback.GetCompilationErrorsAsync();
                var text = await BuildCompilationErrorsContextAsync(errors);
                if (string.IsNullOrWhiteSpace(text))
                {
                    _appendNotice?.Invoke(await FormatNoCompilationErrorsAsync());
                    return;
                }

                await _sendPromptAsync(text);
            }
            catch (Exception ex)
            {
                _appendError?.Invoke(ex.Message);
            }
        }

        private async Task<string> BuildCompilationErrorsContextAsync(IReadOnlyList<BuildError> errors)
        {
            return await CompilationErrorContextBuilder.BuildAsync(
                errors,
                (file, line, ctx) => Task.FromResult(ReadDocumentWindow(file, line, ctx)),
                MaxErrorsWithContext,
                ErrorContextLines);
        }

        private static string ReadDocumentWindow(string file, int line, int contextLines)
        {
            try
            {
                var window = ChatEnvironment.DocumentService?.ReadOpenDocumentWindow(file, line, contextLines);
                if (!string.IsNullOrWhiteSpace(window))
                    return window;

                if (!File.Exists(file))
                    return null;

                var lines = File.ReadAllLines(file);
                if (line < 1 || line > lines.Length)
                    return null;

                var from = Math.Max(1, line - contextLines);
                var to = Math.Min(lines.Length, line + contextLines);
                var sb = new StringBuilder();
                for (var i = from; i <= to; i++)
                    sb.AppendLine(lines[i - 1]);
                return sb.ToString();
            }
            catch
            {
                return null;
            }
        }

        private async Task<string> FormatNoCompilationErrorsAsync()
        {
            var sb = new StringBuilder();
            sb.AppendLine("The build Error List is empty.");

            string output;
            try
            {
                output = await _buildFeedback.GetOutputWindowTextAsync();
            }
            catch (Exception ex)
            {
                output = "Build output unavailable: " + ex.Message;
            }

            if (!string.IsNullOrWhiteSpace(output))
            {
                sb.AppendLine();
                sb.AppendLine("Build output:");
                sb.AppendLine(output);
            }

            return sb.ToString().TrimEnd();
        }

        private async Task CheckCommitBranchAndNotifyAsync(string solutionDir)
        {
            try
            {
                var repoRoot = await _git.GetRepositoryRootAsync(solutionDir);
                var branch = await _git.GetCurrentBranchAsync(repoRoot);
                if (string.Equals(branch, "dev", StringComparison.Ordinal))
                {
                    _appendNotice?.Invoke("Commit is available on the 'dev' branch. Use git_status/git_diff and shell_command to commit changes.");
                }
                else
                {
                    _appendNotice?.Invoke("Commit is only available on the 'dev' branch. Current branch: " + (string.IsNullOrWhiteSpace(branch) ? "(unknown)" : branch));
                }
            }
            catch (Exception ex)
            {
                _appendError?.Invoke("Could not open the commit control: " + ex.Message);
            }
        }
    }
}
