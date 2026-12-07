using NUnit.Framework;

using RPA.Runner;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Services;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class RunStatusMapperTests
{
    [Test]
    public void FromExitCode_MapsAllSevenCodes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(RunStatusMapper.FromExitCode(RunnerExitCode.Success), Is.EqualTo(RunStatus.Succeeded));
            Assert.That(RunStatusMapper.FromExitCode(RunnerExitCode.Faulted), Is.EqualTo(RunStatus.Failed));
            Assert.That(RunStatusMapper.FromExitCode(RunnerExitCode.BadArguments), Is.EqualTo(RunStatus.BadArguments));
            Assert.That(RunStatusMapper.FromExitCode(RunnerExitCode.Cancelled), Is.EqualTo(RunStatus.Cancelled));
            Assert.That(RunStatusMapper.FromExitCode(RunnerExitCode.TimedOut), Is.EqualTo(RunStatus.TimedOut));
            Assert.That(RunStatusMapper.FromExitCode(RunnerExitCode.LoadFailed), Is.EqualTo(RunStatus.LoadFailed));
            Assert.That(RunStatusMapper.FromExitCode(RunnerExitCode.RobotNotFound), Is.EqualTo(RunStatus.NotBuilt));
        });
    }

    [Test]
    public void ToExitCode_MapsTerminalStatusesBack()
    {
        Assert.Multiple(() =>
        {
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.Succeeded), Is.EqualTo(RunnerExitCode.Success));
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.Failed), Is.EqualTo(RunnerExitCode.Faulted));
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.BadArguments), Is.EqualTo(RunnerExitCode.BadArguments));
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.Cancelled), Is.EqualTo(RunnerExitCode.Cancelled));
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.TimedOut), Is.EqualTo(RunnerExitCode.TimedOut));
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.LoadFailed), Is.EqualTo(RunnerExitCode.LoadFailed));
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.NotBuilt), Is.EqualTo(RunnerExitCode.RobotNotFound));
        });
    }

    [Test]
    public void ToExitCode_ReturnsNullForLifecycleStatuses()
    {
        Assert.Multiple(() =>
        {
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.Queued), Is.Null);
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.Running), Is.Null);
            Assert.That(RunStatusMapper.ToExitCode(RunStatus.Interrupted), Is.Null);
        });
    }
}