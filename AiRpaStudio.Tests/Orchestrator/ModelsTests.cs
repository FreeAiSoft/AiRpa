using NUnit.Framework;

using Rpa.Orchestrator.Core.Models;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class ModelsTests
{
    [Test]
    public void RobotDefinition_InitializesDefaults()
    {
        var robot = new RobotDefinition();

        Assert.Multiple(() =>
        {
            Assert.That(robot.DefaultArguments, Is.Not.Null);
            Assert.That(robot.TimeoutSeconds, Is.EqualTo(300));
            Assert.That(robot.Enabled, Is.True);
        });
    }

    [Test]
    public void RunRecord_InitializesOutputs()
    {
        var run = new RunRecord();

        Assert.That(run.Outputs, Is.Not.Null);
    }

    [Test]
    public void QueueItem_InitializesDefaults()
    {
        var item = new QueueItem();

        Assert.Multiple(() =>
        {
            Assert.That(item.Priority, Is.EqualTo(0));
            Assert.That(item.Trigger, Is.EqualTo(RunTrigger.Manual));
        });
    }

    [Test]
    public void Schedule_InitializesDefaults()
    {
        var schedule = new Schedule();

        Assert.Multiple(() =>
        {
            Assert.That(schedule.Trigger, Is.Not.Null);
            Assert.That(schedule.ArgumentsOverride, Is.Not.Null);
            Assert.That(schedule.Enabled, Is.True);
        });
    }

    [Test]
    public void BusinessProcess_InitializesDefaults()
    {
        var process = new BusinessProcess();

        Assert.Multiple(() =>
        {
            Assert.That(process.Enabled, Is.True);
        });
    }

}