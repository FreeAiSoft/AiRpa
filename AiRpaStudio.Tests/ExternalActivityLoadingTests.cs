using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using Agent.Core.Services;
using RPA.Shared.Services;
using NUnit.Framework;
using RPA.Core;
using RPA.Helpers;
using RPA.VsProject;

using IOPath = System.IO.Path;

namespace AiRpaStudio.Tests;

/// <summary>
/// Внешняя активность <c>Activities.ExternalActivitiyTest</c> не входит в <c>AiRpa.sln</c> и не
/// регистрируется в палитре: она собирается отдельно и грузится студией как чужая DLL. Её прямая
/// зависимость — калькулятор <c>ExternalTestCalc</c>, а его четыре операции — транзитивные
/// зависимости (<c>ExternalTestAdd</c>/<c>Subtract</c>/<c>Multiply</c>/<c>Divide</c>), одна сборка
/// на операцию. Проверяется, что весь граф резолвится из <c>bin\Debug</c> активности и что
/// загрузка активности и каждой зависимости логируется и в файл, и в панель «Log».
/// </summary>
[TestFixture]
public class ExternalActivityLoadingTests
{
    private readonly List<string> _tempDirectories = new List<string>();

    [SetUp]
    public void SetUp()
    {
        RobotAssemblyResolver.Uninstall();
    }

    [TearDown]
    public void TearDown()
    {
        RobotAssemblyResolver.Uninstall();

        foreach (string directory in _tempDirectories)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
            catch (IOException)
            {
                // Загруженная в процесс сборка держит файл — каталог останется во временной папке.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        _tempDirectories.Clear();
    }

    [Test]
    public void LoadsExternalActivityAndTransitiveDeps_ProducesResult_AndLogsLoadingToFileAndControl()
    {
        string root = FindRepositoryRoot();
        string activityProject = IOPath.Combine(root, "Activities.ExternalActivitiyTest");
        string csproj = IOPath.Combine(activityProject, "Activities.ExternalActivitiyTest.csproj");
        string activityDll = IOPath.Combine(activityProject, "bin", "Debug", "Activities.ExternalActivitiyTest.dll");

        Build(csproj);
        Assert.That(File.Exists(activityDll), Is.True, "внешняя активность обязана собраться");

        string tempDir = IOPath.Combine(IOPath.GetTempPath(), "external_activity_log_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        _tempDirectories.Add(tempDir);

        string logFile = IOPath.Combine(tempDir, "log.txt");
        var controlLog = new List<string>();

        string previousLogFile = RPA.Logging.Log.LogFilePath;
        Action<int, string> previousSink = RPA.Logging.Log.ControlSink;

        try
        {
            RPA.Logging.Log.LogFilePath = logFile;
            RPA.Logging.Log.ControlSink = (level, message) => controlLog.Add(message);

            RobotAssemblyResolver.InstallForProject(activityProject);

            System.Activities.Activity activity = ActivityRunner.LoadActivityFromAssembly(
                activityDll, "Activities.ExternalActivitiyTest.TestLoadActivityAndRefs");

            WorkflowRunResult result = WorkflowRunEngine.Run(
                activity,
                new Dictionary<string, object> { { "Left", 6.0 }, { "Right", 2.0 } },
                TimeSpan.FromSeconds(60));

            Assert.That(result.IsSuccess, Is.True, result.Description);
            Assert.That(result.GetOutput("Result"), Is.EqualTo("add=8;sub=4;mul=12;div=3"),
                "каждая транзитивная операция обязана выполниться из своей сборки");

            Assert.Multiple(() =>
            {
                Assert.That(controlLog.Any(m => m.Contains("Загрузка внешней активности")), Is.True,
                    "загрузка активности обязана попасть в панель «Log»");
                foreach (string dependency in new[]
                {
                    "ExternalTestCalc", "ExternalTestAdd", "ExternalTestSubtract",
                    "ExternalTestMultiply", "ExternalTestDivide"
                })
                {
                    Assert.That(controlLog.Any(m => m.Contains(dependency)), Is.True,
                        "резолв зависимости " + dependency + " обязан попасть в панель «Log»");
                }
            });

            string fileText = File.ReadAllText(logFile);
            Assert.Multiple(() =>
            {
                Assert.That(fileText, Does.Contain("Загрузка внешней активности"),
                    "загрузка активности обязана попасть в файл журнала");
                foreach (string dependency in new[]
                {
                    "ExternalTestCalc", "ExternalTestAdd", "ExternalTestSubtract",
                    "ExternalTestMultiply", "ExternalTestDivide"
                })
                {
                    Assert.That(fileText, Does.Contain(dependency),
                        "резолв зависимости " + dependency + " обязан попасть в файл журнала");
                }
            });
        }
        finally
        {
            RPA.Logging.Log.ControlSink = previousSink;
            RPA.Logging.Log.LogFilePath = previousLogFile;
        }
    }

    private static void Build(string csproj)
    {
        MsBuildLocation location = VsProjectBuilder.FindMSBuild(MsBuildToolchain.Auto);

        if (!location.Found)
        {
            Assert.Ignore("MSBuild не найден на машине — сборка внешней активности пропущена");
        }

        var log = new List<string>();
        VsBuildResult result = VsProjectBuilder.BuildWithToolchain(
            csproj, "Debug", MsBuildToolchain.Auto, log.Add, restore: false);

        Assert.That(result.Success, Is.True,
            "сборка внешней активности не прошла: " + Environment.NewLine
            + string.Join(Environment.NewLine, result.Errors.Take(10)) + Environment.NewLine
            + log.FirstOrDefault());
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);

        while (directory != null && !File.Exists(IOPath.Combine(directory.FullName, "AiRpa.sln")))
        {
            directory = directory.Parent;
        }

        Assert.That(directory, Is.Not.Null, "не найден корень репозитория (AiRpa.sln)");
        return directory.FullName;
    }
}
