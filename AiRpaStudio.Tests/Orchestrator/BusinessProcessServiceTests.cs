using System;
using System.IO;

using NUnit.Framework;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Services;
using Rpa.Orchestrator.Core.Storage;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class BusinessProcessServiceTests
{
    private string _directory;
    private BusinessProcessService _service;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "orchestrator_bp_" + Guid.NewGuid().ToString("N"));
        _service = new BusinessProcessService(new JsonAppDataStore(_directory));
    }

    [Test]
    public void Create_RequiresName()
    {
        var process = new BusinessProcess { Name = "   ", RobotId = "robot-1" };

        bool ok = _service.Create(process, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Does.Contain("название"));
        });
    }

    [Test]
    public void Create_RequiresExistingRobot()
    {
        var process = new BusinessProcess { Name = "Процесс", RobotId = "missing" };

        bool ok = _service.Create(process, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Does.Contain("робот"));
        });
    }

    [Test]
    public void Create_FillsRobotNameAndPath()
    {
        SeedRobot();

        var process = new BusinessProcess { Name = "Процесс", RobotId = "robot-1" };

        bool ok = _service.Create(process, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.True, error);
            Assert.That(process.Id, Is.Not.Null.And.Not.Empty);
            Assert.That(process.RobotName, Is.EqualTo("Робот"));
            Assert.That(process.RobotPath, Is.EqualTo(@"C:\robots\robot.zip"));
            Assert.That(process.Enabled, Is.True);
        });
    }

    [Test]
    public void Remove_MissingId_ReturnsError()
    {
        bool ok = _service.Remove("missing", out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Does.Contain("не найден"));
        });
    }

    [Test]
    public void RoundTrip_PersistsAllFields()
    {
        SeedRobot();

        var process = new BusinessProcess
        {
            Name = "Обработка заявок",
            Description = "Описание процесса",
            RobotId = "robot-1",
            RobotPath = @"C:\custom\robot.zip"
        };

        Assert.That(_service.Create(process, out _), Is.True);

        var all = _service.GetAll();

        Assert.Multiple(() =>
        {
            Assert.That(all, Has.Count.EqualTo(1));
            Assert.That(all[0].Name, Is.EqualTo("Обработка заявок"));
            Assert.That(all[0].Description, Is.EqualTo("Описание процесса"));
            Assert.That(all[0].RobotId, Is.EqualTo("robot-1"));
            Assert.That(all[0].RobotName, Is.EqualTo("Робот"));
            Assert.That(all[0].RobotPath, Is.EqualTo(@"C:\custom\robot.zip"));
        });
    }

    private void SeedRobot()
    {
        // Реестр роботов регистрирует только готовый пакет (robot.zip), поэтому для
        // тестов сервиса пишем робота напрямую через RobotStore (robots.json).
        var store = new RobotStore(new JsonAppDataStore(_directory));
        store.Save(new[]
        {
            new RobotDefinition
            {
                Id = "robot-1",
                Name = "Робот",
                SourceKind = RobotSourceKind.Package,
                SourcePath = @"C:\robots\robot.zip"
            }
        });
    }
}
