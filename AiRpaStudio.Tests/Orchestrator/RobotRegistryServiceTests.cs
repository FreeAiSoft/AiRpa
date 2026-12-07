using System;
using System.IO;

using NUnit.Framework;

using Rpa.Orchestrator.Core.Services;
using Rpa.Orchestrator.Core.Storage;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class RobotRegistryServiceTests
{
    private string _directory;
    private RobotRegistryService _service;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "orchestrator_registry_" + Guid.NewGuid().ToString("N"));
        _service = new RobotRegistryService(new JsonAppDataStore(_directory));
    }

    [Test]
    public void RegisterFromPackage_MissingFile_ReturnsErrorWithoutThrow()
    {
        bool ok = _service.RegisterFromPackage(Path.Combine(_directory, "no.zip"), out _, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Does.Contain("не найден"));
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
}