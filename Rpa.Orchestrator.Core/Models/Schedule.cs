using System;
using System.Collections.Generic;

using Rpa.Orchestrator.Core.Scheduling;

namespace Rpa.Orchestrator.Core.Models
{
    /// <summary>Правило повтора запуска робота.</summary>
    public sealed class Schedule
    {
        public string Id { get; set; }

        public string RobotId { get; set; }

        public string Name { get; set; }

        public bool Enabled { get; set; }

        public ScheduleTrigger Trigger { get; set; }

        public Dictionary<string, string> ArgumentsOverride { get; set; }

        public DateTimeOffset? LastRunAt { get; set; }

        public DateTimeOffset? NextRunAt { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public Schedule()
        {
            Enabled = true;
            Trigger = new ScheduleTrigger();
            ArgumentsOverride = new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}
