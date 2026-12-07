using System;
using System.Collections.Generic;

namespace Rpa.Orchestrator.Core.Models
{
    /// <summary>Робот в реестре оркестратора: источник, метаданные пакета и аргументы по умолчанию.</summary>
    public sealed class RobotDefinition
    {
        public string Id { get; set; }

        public string Name { get; set; }

        public RobotSourceKind SourceKind { get; set; }

        /// <summary>Путь к <c>robot.zip</c> для пакетного источника.</summary>
        public string SourcePath { get; set; }

        public string PackageId { get; set; }

        public string PackageVersion { get; set; }

        /// <summary>sha256 файла пакета (не путать с contentHash манифеста).</summary>
        public string PackageHash { get; set; }

        public Dictionary<string, string> DefaultArguments { get; set; }

        /// <summary>Предел времени прогона в секундах; по умолчанию 300.</summary>
        public int TimeoutSeconds { get; set; }

        public bool Enabled { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public RobotDefinition()
        {
            DefaultArguments = new Dictionary<string, string>(StringComparer.Ordinal);
            TimeoutSeconds = 300;
            Enabled = true;
        }
    }
}
