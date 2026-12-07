using System;
using System.IO;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Runner
{
    /// <summary>Ищет <c>RpaRunner.exe</c> по настройкам, рядом с приложением или в выводе сборки.</summary>
    public static class RunnerLocator
    {
        public static bool TryLocate(OrchestratorSettings settings, out string runnerPath, out string error)
        {
            runnerPath = null;
            error = null;

            if (settings != null && !string.IsNullOrWhiteSpace(settings.RunnerPath))
            {
                string configured = Path.GetFullPath(settings.RunnerPath);

                if (File.Exists(configured))
                {
                    runnerPath = configured;
                    return true;
                }

                error = "указанный в настройках раннер не найден: " + configured;
                return false;
            }

            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string nextToApp = Path.Combine(baseDirectory, "RpaRunner.exe");

            if (File.Exists(nextToApp))
            {
                runnerPath = nextToApp;
                return true;
            }

            string repositoryRoot = FindRepositoryRoot(baseDirectory);

            if (!string.IsNullOrWhiteSpace(repositoryRoot))
            {
                foreach (string configuration in new[] { "Debug", "Release" })
                {
                    string candidate = Path.Combine(
                        repositoryRoot, "RpaRunner", "bin", configuration, "net472", "RpaRunner.exe");

                    if (File.Exists(candidate))
                    {
                        runnerPath = candidate;
                        return true;
                    }
                }
            }

            error = "раннер не найден: соберите решение (RpaRunner.exe) или укажите путь в настройках";
            return false;
        }

        private static string FindRepositoryRoot(string startDirectory)
        {
            DirectoryInfo directory = new DirectoryInfo(startDirectory);

            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AiRpa.sln")))
            {
                directory = directory.Parent;
            }

            return directory?.FullName;
        }
    }
}