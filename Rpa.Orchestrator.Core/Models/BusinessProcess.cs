using System;

namespace Rpa.Orchestrator.Core.Models
{
    /// <summary>Бизнес-процесс: связывает описание с роботом из реестра и путём к нему.</summary>
    public sealed class BusinessProcess
    {
        public string Id { get; set; }

        /// <summary>Название бизнес-процесса.</summary>
        public string Name { get; set; }

        /// <summary>Описание бизнес-процесса.</summary>
        public string Description { get; set; }

        /// <summary>Идентификатор робота из реестра (<c>robots.json</c>).</summary>
        public string RobotId { get; set; }

        /// <summary>Снимок имени робота на момент создания/обновления.</summary>
        public string RobotName { get; set; }

        /// <summary>Путь к роботу (robot.zip / проект); если пусто — подставляется путь робота из реестра.</summary>
        public string RobotPath { get; set; }

        public bool Enabled { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public BusinessProcess()
        {
            Enabled = true;
        }
    }
}
