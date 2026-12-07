using System;

namespace Rpa.Orchestrator.Core.Scheduling
{
    /// <summary>Тип правила повтора.</summary>
    public enum ScheduleTriggerKind
    {
        Interval,
        Daily,
        Weekly,
        Cron
    }

    /// <summary>Параметры повтора: один набор полей в зависимости от <see cref="Kind"/>.</summary>
    public sealed class ScheduleTrigger
    {
        public ScheduleTriggerKind Kind { get; set; }

        /// <summary>Период для <see cref="ScheduleTriggerKind.Interval"/>.</summary>
        public int IntervalMinutes { get; set; }

        /// <summary>Час для Daily/Weekly (0..23).</summary>
        public int Hour { get; set; }

        /// <summary>Минута для Daily/Weekly (0..59).</summary>
        public int Minute { get; set; }

        /// <summary>Дни недели для Weekly.</summary>
        public DayOfWeek[] DaysOfWeek { get; set; }

        /// <summary>5-полевое cron-выражение для Cron.</summary>
        public string Cron { get; set; }
    }
}
