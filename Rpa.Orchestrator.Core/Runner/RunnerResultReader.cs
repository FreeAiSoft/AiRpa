using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

using RPA.Runner;

namespace Rpa.Orchestrator.Core.Runner
{
    /// <summary>Читает <c>result.json</c>, который пишет раннер, в модель <see cref="RunnerOutcome"/>.</summary>
    public static class RunnerResultReader
    {
        public static bool TryRead(string resultPath, out RunnerOutcome outcome, out string error)
        {
            outcome = null;
            error = null;

            try
            {
                if (string.IsNullOrWhiteSpace(resultPath) || !File.Exists(resultPath))
                {
                    error = "файл результата не найден: " + (resultPath ?? string.Empty);
                    return false;
                }

                string json = File.ReadAllText(resultPath, Encoding.UTF8);
                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                object deserialized = serializer.DeserializeObject(json);

                if (!(deserialized is IDictionary<string, object> root))
                {
                    error = "файл результата не является JSON-объектом: " + resultPath;
                    return false;
                }

                outcome = new RunnerOutcome
                {
                    RunId = GetString(root, "runId"),
                    ExitCode = GetEnum(root, "exitCode"),
                    State = GetString(root, "state"),
                    TimedOut = GetBool(root, "timedOut"),
                    ErrorText = GetString(root, "error"),
                    SourceKind = GetString(root, "source"),
                    ProjectPath = GetString(root, "project"),
                    AssemblyPath = GetString(root, "assembly"),
                    WorkflowPath = GetString(root, "workflow"),
                    TypeName = GetString(root, "type"),
                    BinDirectory = GetString(root, "bin"),
                    PackagePath = GetString(root, "package"),
                    PackageId = GetString(root, "packageId"),
                    PackageVersion = GetString(root, "packageVersion"),
                    PackageContentHash = GetString(root, "packageHash"),
                    StartedAt = GetDateTimeOffset(root, "startedAt"),
                    FinishedAt = GetDateTimeOffset(root, "finishedAt")
                };

                if (root.TryGetValue("outputs", out object outputsValue) && outputsValue is IDictionary<string, object> outputs)
                {
                    foreach (KeyValuePair<string, object> pair in outputs)
                    {
                        outcome.Outputs[pair.Key] = Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = "не удалось прочитать результат прогона: " + ex.Message;
                return false;
            }
        }

        private static string GetString(IDictionary<string, object> root, string key)
        {
            if (root.TryGetValue(key, out object value) && value != null)
            {
                return Convert.ToString(value, CultureInfo.InvariantCulture);
            }

            return string.Empty;
        }

        private static bool GetBool(IDictionary<string, object> root, string key)
        {
            if (root.TryGetValue(key, out object value) && value != null)
            {
                return Convert.ToBoolean(value, CultureInfo.InvariantCulture);
            }

            return false;
        }

        private static RunnerExitCode GetEnum(IDictionary<string, object> root, string key)
        {
            if (root.TryGetValue(key, out object value) && value != null)
            {
                return (RunnerExitCode)Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }

            return RunnerExitCode.Success;
        }

        private static DateTimeOffset GetDateTimeOffset(IDictionary<string, object> root, string key)
        {
            if (root.TryGetValue(key, out object value) && value != null)
            {
                string text = Convert.ToString(value, CultureInfo.InvariantCulture);

                if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed))
                {
                    return parsed;
                }
            }

            return default(DateTimeOffset);
        }
    }
}