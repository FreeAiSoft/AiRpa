using System;
using System.IO;

using NUnit.Framework;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Storage;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class StoresTests
{
    [Test]
    public void RobotStore_RoundTripsThroughAppDataStore()
    {
        string directory = CreateTempDirectory();
        var store = new JsonAppDataStore(directory);
        var robotStore = new RobotStore(store);

        robotStore.Save(new[] { new RobotDefinition { Id = "r1", Name = "Robot" } });

        var robots = robotStore.GetAll();

        Assert.Multiple(() =>
        {
            Assert.That(robots, Has.Count.EqualTo(1));
            Assert.That(robots[0].Name, Is.EqualTo("Robot"));
            Assert.That(File.Exists(Path.Combine(directory, "robots.json")), Is.True);
        });
    }

    [Test]
    public void ScheduleStore_RoundTrips()
    {
        string directory = CreateTempDirectory();
        var scheduleStore = new ScheduleStore(new JsonAppDataStore(directory));

        scheduleStore.Save(new[] { new Schedule { Id = "s1", RobotId = "r1", Name = "Daily" } });

        Assert.That(scheduleStore.GetAll(), Has.Count.EqualTo(1));
    }

    [Test]
    public void RunStore_RoundTrips()
    {
        string directory = CreateTempDirectory();
        var runStore = new RunStore(new JsonAppDataStore(directory));

        runStore.Save(new[] { new RunRecord { RunId = "run-1", RobotId = "r1", Status = RunStatus.Queued } });

        Assert.That(runStore.GetAll(), Has.Count.EqualTo(1));
    }

    [Test]
    public void QueueStore_RoundTrips()
    {
        string directory = CreateTempDirectory();
        var queueStore = new QueueStore(new JsonAppDataStore(directory));

        queueStore.Save(new[] { new QueueItem { RunId = "run-1", RobotId = "r1", Priority = 1 } });

        Assert.That(queueStore.GetAll(), Has.Count.EqualTo(1));
    }

    [Test]
    public void SettingsStore_UsesDefaultsWhenMissing()
    {
        var store = new JsonAppDataStore(CreateTempDirectory());
        var settingsStore = new SettingsStore(store);

        OrchestratorSettings settings = settingsStore.Get();

        Assert.Multiple(() =>
        {
            Assert.That(settings.MaxParallelRuns, Is.EqualTo(1));
            Assert.That(settings.DefaultTimeoutSeconds, Is.EqualTo(300));
        });
    }

    [Test]
    public void BusinessProcessStore_RoundTrips()
    {
        string directory = CreateTempDirectory();
        var store = new BusinessProcessStore(new JsonAppDataStore(directory));

        store.Save(new[] { new BusinessProcess { Id = "bp1", Name = "Обработка", RobotId = "r1" } });

        var processes = store.GetAll();

        Assert.Multiple(() =>
        {
            Assert.That(processes, Has.Count.EqualTo(1));
            Assert.That(processes[0].Name, Is.EqualTo("Обработка"));
            Assert.That(File.Exists(Path.Combine(directory, "businessProcesses.json")), Is.True);
        });
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "orch_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
