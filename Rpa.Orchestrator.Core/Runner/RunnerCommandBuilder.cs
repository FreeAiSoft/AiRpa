using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Runner
{
    /// <summary>
    /// Формирует командную строку <c>RpaRunner.exe</c> для прогона пакета робота.
    /// Порядок и кавычки — часть контракта: раннер разбирает аргументы по именованным флагам.
    /// </summary>
    public static class RunnerCommandBuilder
    {
        /// <summary>
        /// Кавычки для одного аргумента командной строки (аналог <c>ProcessStartInfo.ArgumentList</c>,
        /// которого нет на net472): значение без пробелов/табов/кавычек не трогаем, иначе оборачиваем
        /// и экранируем внутренние кавычки.
        /// </summary>
        public static string Quote(string argument)
        {
            string value = argument ?? string.Empty;

            if (value.Length > 0 && value.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
            {
                return value;
            }

            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        /// <summary>Соединяет аргументы в одну строку через пробел, применяя <see cref="Quote"/>.</summary>
        public static string BuildArguments(IEnumerable<string> arguments)
        {
            var text = new StringBuilder();

            foreach (string argument in arguments ?? Array.Empty<string>())
            {
                if (text.Length > 0)
                {
                    text.Append(' ');
                }

                text.Append(Quote(argument));
            }

            return text.ToString();
        }

        /// <summary>Сериализует словарь аргументов в JSON для флага <c>--args</c>.</summary>
        public static string SerializeArguments(IDictionary<string, string> arguments)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            return serializer.Serialize(arguments ?? new Dictionary<string, string>(StringComparer.Ordinal));
        }

        /// <summary>
        /// Собирает аргументы прогона пакета: <c>--package --package-cache --args --run-id --out --log [--timeout]</c>.
        /// </summary>
        public static string[] Build(
            RobotDefinition robot,
            string runId,
            string resultPath,
            string logPath,
            string packageCacheRoot,
            IDictionary<string, string> argumentsOverride = null)
        {
            if (robot == null)
            {
                throw new ArgumentNullException(nameof(robot));
            }

            IDictionary<string, string> arguments = MergeArguments(robot.DefaultArguments, argumentsOverride);

            var args = new List<string>
            {
                "--package", robot.SourcePath ?? string.Empty,
                "--package-cache", packageCacheRoot ?? string.Empty,
                "--args", SerializeArguments(arguments),
                "--run-id", runId ?? string.Empty,
                "--out", resultPath ?? string.Empty,
                "--log", logPath ?? string.Empty
            };

            if (robot.TimeoutSeconds > 0)
            {
                args.Add("--timeout");
                args.Add(robot.TimeoutSeconds.ToString(CultureInfo.InvariantCulture));
            }

            return args.ToArray();
        }

        private static Dictionary<string, string> MergeArguments(
            IDictionary<string, string> defaults,
            IDictionary<string, string> overrides)
        {
            var merged = new Dictionary<string, string>(StringComparer.Ordinal);

            if (defaults != null)
            {
                foreach (KeyValuePair<string, string> pair in defaults)
                {
                    merged[pair.Key] = pair.Value;
                }
            }

            if (overrides != null)
            {
                foreach (KeyValuePair<string, string> pair in overrides)
                {
                    merged[pair.Key] = pair.Value;
                }
            }

            return merged;
        }
    }
}