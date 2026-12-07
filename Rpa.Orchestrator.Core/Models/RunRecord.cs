using System;
using System.Collections.Generic;

namespace Rpa.Orchestrator.Core.Models
{
    /// <summary>Запись одного прогона: журнал и текущие состояния.</summary>
    public sealed class RunRecord
    {
        public string RunId { get; set; }

        public string RobotId { get; set; }

        public string RobotName { get; set; }

        public RunTrigger Trigger { get; set; }

        public string ScheduleName { get; set; }

        public RunStatus Status { get; set; }

        public int? ExitCode { get; set; }

        public string State { get; set; }

        public Dictionary<string, string> Outputs { get; set; }

        public string ErrorText { get; set; }

        public DateTimeOffset? StartedAt { get; set; }

        public DateTimeOffset? FinishedAt { get; set; }

        public long DurationMs { get; set; }

        public string ResultPath { get; set; }

        public string LogPath { get; set; }

        public RunRecord()
        {
            Outputs = new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}
