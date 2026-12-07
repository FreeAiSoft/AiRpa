namespace Rpa.Orchestrator.Core.Models
{
    /// <summary>Источник робота. В v1 оркестратор запускает только пакеты (<c>robot.zip</c>).</summary>
    public enum RobotSourceKind
    {
        Package,
        Project,
        Workflow,
        Assembly
    }

    /// <summary>Что запустило прогон: кнопка «Запустить сейчас» или правило расписания.</summary>
    public enum RunTrigger
    {
        Manual,
        Schedule
    }

    /// <summary>Жизненный цикл прогона: от очереди до терминального итога.</summary>
    public enum RunStatus
    {
        Queued,
        Running,
        Succeeded,
        Failed,
        Cancelled,
        TimedOut,
        LoadFailed,
        NotBuilt,
        BadArguments,
        Interrupted
    }
}
