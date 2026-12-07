using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using NUnit.Framework;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Scheduling;
using Rpa.Orchestrator.Core.Storage;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class RunRepositoryTests
{
    [Test]
    public void RoundTrip_RestoresAllFields()
    {
        string directory = CreateTempDirectory();
        var store = new JsonAppDataStore(directory);

        var robot = new RobotDefinition
        {
            Id = "robot-1",
            Name = "Эталон",
            SourceKind = RobotSourceKind.Package,
            SourcePath = @"C:\packages\robot.zip",
            PackageId = "Net472Robot",
            PackageVersion = "1.0.0",
            PackageHash = new string('a', 64),
            TimeoutSeconds = 600,
            Enabled = false,
            CreatedAt = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(3))
        };
        robot.DefaultArguments["InputText"] = "max";

        var schedule = new Schedule
        {
            Id = "schedule-1",
            RobotId = "robot-1",
            Name = "Каждый час",
            Enabled = true,
            Trigger = new ScheduleTrigger { Kind = ScheduleTriggerKind.Interval, IntervalMinutes = 60 },
            LastRunAt = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.FromHours(3)),
            NextRunAt = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(3)),
            CreatedAt = new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.FromHours(3))
        };
        schedule.ArgumentsOverride["InputText"] = "auto";

        var run = new RunRecord
        {
            RunId = "run-1",
            RobotId = "robot-1",
            RobotName = "Эталон",
            Trigger = RunTrigger.Manual,
            Status = RunStatus.Succeeded,
            ExitCode = 0,
            State = "Completed",
            ErrorText = string.Empty,
            StartedAt = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(3)),
            FinishedAt = new DateTimeOffset(2026, 1, 1, 10, 0, 2, TimeSpan.FromHours(3)),
            DurationMs = 2000,
            ResultPath = @"C:\runs\run-1.result.json",
            LogPath = @"C:\runs\run-1.run.jsonl"
        };
        run.Outputs["Result"] = "MAX";

        var item = new QueueItem
        {
            RunId = "run-1",
            RobotId = "robot-1",
            EnqueuedAt = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(3)),
            Priority = 2
        };

        store.Save("robots.json", new List<RobotDefinition> { robot });
        store.Save("schedules.json", new List<Schedule> { schedule });
        store.Save("runs.json", new List<RunRecord> { run });
        store.Save("queue.json", new List<QueueItem> { item });

        var robots = store.Load<List<RobotDefinition>>("robots.json");
        var schedules = store.Load<List<Schedule>>("schedules.json");
        var runs = store.Load<List<RunRecord>>("runs.json");
        var queue = store.Load<List<QueueItem>>("queue.json");

        Assert.Multiple(() =>
        {
            AssertRobot(robots[0], robot);
            AssertSchedule(schedules[0], schedule);
            AssertRun(runs[0], run);
            AssertQueueItem(queue[0], item);
        });
    }

    [Test]
    public void Load_MissingFile_ReturnsNewInstance()
    {
        var store = new JsonAppDataStore(CreateTempDirectory());

        var value = store.Load<List<RobotDefinition>>("robots.json");

        Assert.Multiple(() =>
        {
            Assert.That(value, Is.Not.Null);
            Assert.That(value, Is.Empty);
        });
    }

    [Test]
    public void Save_WritesAtomically_NoPartialFileOnFailure()
    {
        string directory = CreateTempDirectory();
        var store = new JsonAppDataStore(directory);

        // Подсовываем каталог на месте целевого файла, чтобы запись упала.
        Directory.CreateDirectory(Path.Combine(directory, "robots.json"));

        Assert.Throws<IOException>(() => store.Save("robots.json", new List<RobotDefinition> { new RobotDefinition() }));

        Assert.That(Directory.GetFiles(directory, "*.tmp"), Is.Empty);
    }

    [Test]
    public void SaveTwice_DoesNotDuplicate()
    {
        string directory = CreateTempDirectory();
        var store = new JsonAppDataStore(directory);

        store.Save("robots.json", new List<RobotDefinition> { new RobotDefinition { Id = "a" } });
        store.Save("robots.json", new List<RobotDefinition>
        {
            new RobotDefinition { Id = "a" },
            new RobotDefinition { Id = "b" }
        });

        var robots = store.Load<List<RobotDefinition>>("robots.json");

        Assert.Multiple(() =>
        {
            Assert.That(robots, Has.Count.EqualTo(2));
            Assert.That(robots.Select(r => r.Id), Is.EqualTo(new[] { "a", "b" }));
        });
    }

    private static void AssertRobot(RobotDefinition actual, RobotDefinition expected)
    {
        Assert.That(actual.Id, Is.EqualTo(expected.Id));
        Assert.That(actual.Name, Is.EqualTo(expected.Name));
        Assert.That(actual.SourceKind, Is.EqualTo(expected.SourceKind));
        Assert.That(actual.SourcePath, Is.EqualTo(expected.SourcePath));
        Assert.That(actual.PackageId, Is.EqualTo(expected.PackageId));
        Assert.That(actual.PackageVersion, Is.EqualTo(expected.PackageVersion));
        Assert.That(actual.PackageHash, Is.EqualTo(expected.PackageHash));
        Assert.That(actual.DefaultArguments, Is.EqualTo(expected.DefaultArguments));
        Assert.That(actual.TimeoutSeconds, Is.EqualTo(expected.TimeoutSeconds));
        Assert.That(actual.Enabled, Is.EqualTo(expected.Enabled));
        Assert.That(actual.CreatedAt, Is.EqualTo(expected.CreatedAt));
        Assert.That(actual.CreatedAt.Offset, Is.EqualTo(expected.CreatedAt.Offset));
    }

    private static void AssertSchedule(Schedule actual, Schedule expected)
    {
        Assert.That(actual.Id, Is.EqualTo(expected.Id));
        Assert.That(actual.RobotId, Is.EqualTo(expected.RobotId));
        Assert.That(actual.Name, Is.EqualTo(expected.Name));
        Assert.That(actual.Enabled, Is.EqualTo(expected.Enabled));
        Assert.That(actual.Trigger.Kind, Is.EqualTo(expected.Trigger.Kind));
        Assert.That(actual.Trigger.IntervalMinutes, Is.EqualTo(expected.Trigger.IntervalMinutes));
        Assert.That(actual.ArgumentsOverride, Is.EqualTo(expected.ArgumentsOverride));
        Assert.That(actual.LastRunAt, Is.EqualTo(expected.LastRunAt));
        Assert.That(actual.LastRunAt.Value.Offset, Is.EqualTo(expected.LastRunAt.Value.Offset));
        Assert.That(actual.NextRunAt, Is.EqualTo(expected.NextRunAt));
        Assert.That(actual.NextRunAt.Value.Offset, Is.EqualTo(expected.NextRunAt.Value.Offset));
        Assert.That(actual.CreatedAt, Is.EqualTo(expected.CreatedAt));
        Assert.That(actual.CreatedAt.Offset, Is.EqualTo(expected.CreatedAt.Offset));
    }

    private static void AssertRun(RunRecord actual, RunRecord expected)
    {
        Assert.That(actual.RunId, Is.EqualTo(expected.RunId));
        Assert.That(actual.RobotId, Is.EqualTo(expected.RobotId));
        Assert.That(actual.RobotName, Is.EqualTo(expected.RobotName));
        Assert.That(actual.Trigger, Is.EqualTo(expected.Trigger));
        Assert.That(actual.Status, Is.EqualTo(expected.Status));
        Assert.That(actual.ExitCode, Is.EqualTo(expected.ExitCode));
        Assert.That(actual.State, Is.EqualTo(expected.State));
        Assert.That(actual.Outputs, Is.EqualTo(expected.Outputs));
        Assert.That(actual.ErrorText, Is.EqualTo(expected.ErrorText));
        Assert.That(actual.StartedAt, Is.EqualTo(expected.StartedAt));
        Assert.That(actual.StartedAt.Value.Offset, Is.EqualTo(expected.StartedAt.Value.Offset));
        Assert.That(actual.FinishedAt, Is.EqualTo(expected.FinishedAt));
        Assert.That(actual.FinishedAt.Value.Offset, Is.EqualTo(expected.FinishedAt.Value.Offset));
        Assert.That(actual.DurationMs, Is.EqualTo(expected.DurationMs));
        Assert.That(actual.ResultPath, Is.EqualTo(expected.ResultPath));
        Assert.That(actual.LogPath, Is.EqualTo(expected.LogPath));
    }

    private static void AssertQueueItem(QueueItem actual, QueueItem expected)
    {
        Assert.That(actual.RunId, Is.EqualTo(expected.RunId));
        Assert.That(actual.RobotId, Is.EqualTo(expected.RobotId));
        Assert.That(actual.EnqueuedAt, Is.EqualTo(expected.EnqueuedAt));
        Assert.That(actual.EnqueuedAt.Offset, Is.EqualTo(expected.EnqueuedAt.Offset));
        Assert.That(actual.Priority, Is.EqualTo(expected.Priority));
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "orch_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
