using NUnit.Framework;

using RPA.Orchestrator.Contracts.Packages;
using RPA.Runner;
using Rpa.Orchestrator.Core.Models;

namespace AiRpaStudio.Tests.Orchestrator;

/// <summary>
/// Smoke-тест Фазы 0: ядро оркестратора подключено к тестам и видит
/// контракты, от которых зависит (раннер и формат пакета).
/// </summary>
[TestFixture]
public class OrchestratorSmokeTests
{
    [Test]
    public void CoreProject_ReferencesExpectedContracts()
    {
        Assert.That(typeof(RunnerExitCode).Assembly, Is.Not.Null);
        Assert.That(typeof(RobotPackageReader).Assembly, Is.Not.Null);
        Assert.That(typeof(RobotDefinition).Assembly, Is.Not.Null);
    }
}
