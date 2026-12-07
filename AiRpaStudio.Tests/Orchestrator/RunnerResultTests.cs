using System.IO;

using NUnit.Framework;

using RPA.Runner;

using Rpa.Orchestrator.Core.Runner;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class RunnerResultTests
{
    [Test]
    public void Read_Success_FillsOutputs()
    {
        string path = WriteTemp("result_success.json",
            "{\"runId\":\"run-1\",\"status\":\"success\",\"exitCode\":0,\"state\":\"Completed\",\"timedOut\":false,"
            + "\"outputs\":{\"Result\":\"MAX\"},\"error\":\"\",\"startedAt\":\"2026-01-01T10:00:00.0000000+00:00\","
            + "\"finishedAt\":\"2026-01-01T10:00:02.0000000+00:00\"}");

        bool ok = RunnerResultReader.TryRead(path, out RunnerOutcome outcome, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.True, error);
            Assert.That(outcome.ExitCode, Is.EqualTo(RunnerExitCode.Success));
            Assert.That(outcome.State, Is.EqualTo("Completed"));
            Assert.That(outcome.Outputs["Result"], Is.EqualTo("MAX"));
            Assert.That(outcome.DurationMs, Is.EqualTo(2000));
        });
    }

    [Test]
    public void Read_Failed_FillsErrorText()
    {
        string path = WriteTemp("result_failed.json",
            "{\"runId\":\"run-2\",\"exitCode\":1,\"state\":\"Faulted\",\"outputs\":{},\"error\":\"boom\"}");

        bool ok = RunnerResultReader.TryRead(path, out RunnerOutcome outcome, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.True, error);
            Assert.That(outcome.ExitCode, Is.EqualTo(RunnerExitCode.Faulted));
            Assert.That(outcome.ErrorText, Is.EqualTo("boom"));
        });
    }

    [Test]
    public void Read_MissingFile_ReturnsFalse()
    {
        bool ok = RunnerResultReader.TryRead(Path.Combine(Path.GetTempPath(), "no_such_result.json"), out _, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Does.Contain("не найден"));
        });
    }

    [Test]
    public void Read_PartialJson_ReturnsFalseWithoutThrow()
    {
        string path = WriteTemp("result_partial.json", "{not json");

        bool ok = RunnerResultReader.TryRead(path, out _, out string error);

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Is.Not.Empty);
        });
    }

    private static string WriteTemp(string fileName, string content)
    {
        string path = Path.Combine(Path.GetTempPath(), "orchestrator_" + fileName);
        File.WriteAllText(path, content);
        return path;
    }
}