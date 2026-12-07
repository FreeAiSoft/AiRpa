using System;

namespace Rpa.Orchestrator.Core.Models
{
    /// <summary>Элемент FIFO-очереди запусков.</summary>
    public sealed class QueueItem
    {
        public string RunId { get; set; }

        public string RobotId { get; set; }

        public DateTimeOffset EnqueuedAt { get; set; }

        /// <summary>Приоритет; по умолчанию 0.</summary>
        public int Priority { get; set; }
        /// <summary>Что породило запуск: кнопка «Запустить сейчас» или правило расписания.</summary>
        public RunTrigger Trigger { get; set; }

        /// <summary>Имя расписания, если запуск пришёл по расписанию.</summary>
        public string ScheduleName { get; set; }


        public QueueItem()
        {
            Priority = 0;
            Trigger = RunTrigger.Manual;
        }
    }
}
