using System;

using RPA.Runner;

using Rpa.Orchestrator.Core.Models;

namespace Rpa.Orchestrator.Core.Services
{
    /// <summary>Единая таблица «код возврата раннера ↔ статус прогона оркестратора».</summary>
    public static class RunStatusMapper
    {
        public static RunStatus FromExitCode(RunnerExitCode code)
        {
            switch (code)
            {
                case RunnerExitCode.Success:
                    return RunStatus.Succeeded;
                case RunnerExitCode.Faulted:
                    return RunStatus.Failed;
                case RunnerExitCode.BadArguments:
                    return RunStatus.BadArguments;
                case RunnerExitCode.Cancelled:
                    return RunStatus.Cancelled;
                case RunnerExitCode.TimedOut:
                    return RunStatus.TimedOut;
                case RunnerExitCode.LoadFailed:
                    return RunStatus.LoadFailed;
                case RunnerExitCode.RobotNotFound:
                    return RunStatus.NotBuilt;
                default:
                    throw new ArgumentOutOfRangeException(nameof(code), code, null);
            }
        }

        /// <summary>Обратный маппинг; для «жизненных» статусов (очередь/выполнение/прервано) кода нет.</summary>
        public static RunnerExitCode? ToExitCode(RunStatus status)
        {
            switch (status)
            {
                case RunStatus.Succeeded:
                    return RunnerExitCode.Success;
                case RunStatus.Failed:
                    return RunnerExitCode.Faulted;
                case RunStatus.BadArguments:
                    return RunnerExitCode.BadArguments;
                case RunStatus.Cancelled:
                    return RunnerExitCode.Cancelled;
                case RunStatus.TimedOut:
                    return RunnerExitCode.TimedOut;
                case RunStatus.LoadFailed:
                    return RunnerExitCode.LoadFailed;
                case RunStatus.NotBuilt:
                    return RunnerExitCode.RobotNotFound;
                default:
                    return null;
            }
        }
    }
}
