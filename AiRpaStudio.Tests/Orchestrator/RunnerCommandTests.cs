using System;
using System.Collections.Generic;

using NUnit.Framework;

using Rpa.Orchestrator.Core.Models;
using Rpa.Orchestrator.Core.Runner;

namespace AiRpaStudio.Tests.Orchestrator;

[TestFixture]
public class RunnerCommandTests
{
    [Test]
    public void Quote_NoSpecialChars_ReturnsAsIs()
    {
        Assert.That(RunnerCommandBuilder.Quote("plain"), Is.EqualTo("plain"));
    }

    [Test]
    public void Quote_WithSpace_WrapsInQuotes()
    {
        Assert.That(RunnerCommandBuilder.Quote("has space"), Is.EqualTo("\"has space\""));
    }

    [Test]
    public void Quote_WithEmbeddedQuote_Escapes()
    {
        Assert.That(RunnerCommandBuilder.Quote("say \"hi\""), Is.EqualTo("\"say \\\"hi\\\"\""));
    }

    [Test]
    public void Quote_WithAmpersandPipe_DoesNotBreak()
    {
        Assert.That(RunnerCommandBuilder.Quote("a&b|c"), Is.EqualTo("a&b|c"));
    }

    [Test]
    public void Quote_NonAscii_KeepsUtf8()
    {
        Assert.That(RunnerCommandBuilder.Quote("максимум"), Is.EqualTo("максимум"));
    }

    [Test]
    public void Build_ProducesExpectedArgumentOrder()
    {
        var robot = new RobotDefinition
        {
            SourcePath = @"C:\robots\demo.zip",
            TimeoutSeconds = 90,
            DefaultArguments = new Dictionary<string, string> { { "InputText", "max" } }
        };

        string[] args = RunnerCommandBuilder.Build(robot, "run-1", @"C:\out\result.json", @"C:\out\run.jsonl", @"C:\cache");

        Assert.That(args, Is.EqualTo(new[]
        {
            "--package", @"C:\robots\demo.zip",
            "--package-cache", @"C:\cache",
            "--args", "{\"InputText\":\"max\"}",
            "--run-id", "run-1",
            "--out", @"C:\out\result.json",
            "--log", @"C:\out\run.jsonl",
            "--timeout", "90"
        }));
    }

    [Test]
    public void Build_UsesGivenRunIdAndTimeout()
    {
        var robot = new RobotDefinition { SourcePath = "r.zip", TimeoutSeconds = 0 };

        string[] args = RunnerCommandBuilder.Build(robot, "abc-123", "result.json", "run.jsonl", "cache");

        Assert.That(args, Does.Contain("abc-123"));
        Assert.That(args, Does.Not.Contain("--timeout"));
    }
}