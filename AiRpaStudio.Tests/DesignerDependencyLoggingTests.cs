using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RPA.Core.Workflow;
using IOPath = System.IO.Path;

namespace AiRpaStudio.Tests;

/// <summary>
/// Регрессия «транзитивные зависимости XAML-активностей грузятся молча»: весь процесс определения
/// и загрузки зависимостей обязан логироваться и в файл журнала, и в панель «Log», с уровнями.
/// </summary>
[TestFixture]
public class DesignerDependencyLoggingTests
{
    [Test]
    public void EnsureDependencies_LogsFullProcess_ToControlAndFile_WithLevels()
    {
        string directory = MakeTempDir();
        string logFile = IOPath.Combine(directory, "log.txt");
        var controlLog = new List<Tuple<int, string>>();

        string previousLogFile = RPA.Logging.Log.LogFilePath;
        Action<int, string> previousSink = RPA.Logging.Log.ControlSink;

        try
        {
            RPA.Logging.Log.LogFilePath = logFile;
            RPA.Logging.Log.ControlSink = (level, message) => controlLog.Add(Tuple.Create(level, message));

            string csproj = WritePackagesConfigProject(directory, withCommon: true);

            NuGetActivityPaletteLoader.EnsureDependencies(csproj);

            string fileText = File.ReadAllText(logFile);

            Assert.Multiple(() =>
            {
                // Файл журнала.
                Assert.That(fileText, Does.Contain("EnsureDependencies"), "старт подготовки не попал в файл");
                Assert.That(fileText, Does.Contain("Fake.Activities"), "пакет не попал в файл");
                Assert.That(fileText, Does.Contain("Common"), "транзитивная зависимость не попала в файл");
                Assert.That(fileText, Does.Contain("предзагрузка"), "предзагрузка DLL не попала в файл");
                Assert.That(fileText, Does.Contain("[Info]"), "уровень Info обязан писаться в файл");

                // Панель «Log».
                Assert.That(controlLog.Any(e => e.Item2.Contains("Fake.Activities")), Is.True,
                    "пакет не попал в панель «Log»");
                Assert.That(controlLog.Any(e => e.Item2.Contains("Common")), Is.True,
                    "транзитивная зависимость не попала в панель «Log»");
                Assert.That(controlLog.Any(e => e.Item2.Contains("предзагрузка")), Is.True,
                    "предзагрузка DLL не попала в панель «Log»");
                Assert.That(controlLog.Any(e => e.Item1 == (int)RpaCommon.Enums.LogLevel.Info), Is.True,
                    "нет сообщений уровня Info в панели «Log»");
            });
        }
        finally
        {
            RPA.Logging.Log.ControlSink = previousSink;
            RPA.Logging.Log.LogFilePath = previousLogFile;
            TryDeleteDirectory(directory);
        }
    }

    [Test]
    public void EnsureDependencies_MissingTransitiveDependency_LogsWarning()
    {
        string directory = MakeTempDir();
        var controlLog = new List<Tuple<int, string>>();

        Action<int, string> previousSink = RPA.Logging.Log.ControlSink;
        try
        {
            RPA.Logging.Log.ControlSink = (level, message) => controlLog.Add(Tuple.Create(level, message));

            string csproj = WritePackagesConfigProject(directory, withCommon: false);

            NuGetActivityPaletteLoader.EnsureDependencies(csproj);

            Assert.That(
                controlLog.Any(e => e.Item2.Contains("Common") && e.Item1 == (int)RpaCommon.Enums.LogLevel.Warn),
                Is.True,
                "ненайденная транзитивная зависимость обязана логироваться уровнем Warn, а не молча");
        }
        finally
        {
            RPA.Logging.Log.ControlSink = previousSink;
            TryDeleteDirectory(directory);
        }
    }

    [Test]
    public void ResolveAssembly_LogsWhyDependencyWasNotLoaded()
    {
        string directory = MakeTempDir();
        var controlLog = new List<Tuple<int, string>>();

        Action<int, string> previousSink = RPA.Logging.Log.ControlSink;
        try
        {
            RPA.Logging.Log.ControlSink = (level, message) => controlLog.Add(Tuple.Create(level, message));

            var resolved = NuGetActivityPaletteLoader.ResolveAssembly(
                "Not.Installed, Version=1.0.0.0",
                new List<string> { directory },
                directory);

            Assert.That(resolved, Is.Null, "ненайденная сборка не должна резолвиться");
            Assert.That(
                controlLog.Any(e => e.Item2.Contains("Not.Installed") && e.Item1 == (int)RpaCommon.Enums.LogLevel.Warn),
                Is.True,
                "причина отказа резолва обязана логироваться уровнем Warn");
        }
        finally
        {
            RPA.Logging.Log.ControlSink = previousSink;
            TryDeleteDirectory(directory);
        }
    }

    [Test]
    public void NuGetActivityPaletteLoader_ResolveFailures_AreNotSilent()
    {
        string source = ReadSource("AiRpaStudio", "Core", "Workflow", "NuGetActivityPaletteLoader.cs");

        Assert.Multiple(() =>
        {
            Assert.That(source, Does.Contain("Log.Loading"), "резолвер зависимостей обязан писать в лог");
            Assert.That(source, Does.Contain("ErrorText.Of(ex)"), "ошибки резолва обязаны логироваться со стеком");
            Assert.That(source, Does.Contain("ошибка резолва зависимости"),
                "молчаливый catch в OnAssemblyResolve должен быть заменён логированием");
        });
    }

    private static string WritePackagesConfigProject(string directory, bool withCommon)
    {
        string packages = IOPath.Combine(directory, "packages");

        string mainLib = IOPath.Combine(packages, "Fake.Activities.1.0.0", "lib", "net472");
        Directory.CreateDirectory(mainLib);
        File.Copy(typeof(DesignerDependencyLoggingTests).Assembly.Location, IOPath.Combine(mainLib, "Fake.Activities.dll"));
        File.WriteAllText(
            IOPath.Combine(packages, "Fake.Activities.1.0.0", "Fake.Activities.nuspec"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<package><metadata><dependencies>" +
            "<group targetFramework=\"net472\">" +
            "<dependency id=\"Common\" version=\"[2.0.0]\" />" +
            "</group></dependencies></metadata></package>");

        if (withCommon)
        {
            string commonLib = IOPath.Combine(packages, "Common.2.0.0", "lib", "net472");
            Directory.CreateDirectory(commonLib);
            File.Copy(typeof(DesignerDependencyLoggingTests).Assembly.Location, IOPath.Combine(commonLib, "Common.dll"));
        }

        string csproj = IOPath.Combine(directory, "Legacy.csproj");
        File.WriteAllText(csproj,
            "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">" +
            "<PropertyGroup><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion></PropertyGroup></Project>");
        File.WriteAllText(IOPath.Combine(directory, "packages.config"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><packages>" +
            "<package id=\"Fake.Activities\" version=\"1.0.0\" targetFramework=\"net472\" /></packages>");

        return csproj;
    }

    private static string MakeTempDir()
    {
        string directory = IOPath.Combine(IOPath.GetTempPath(), "designer-dependency-logging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void TryDeleteDirectory(string directory)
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

    private static string ReadSource(params string[] parts)
    {
        string path = IOPath.Combine(new[] { FindRepositoryRoot() }.Concat(parts).ToArray());
        Assert.That(File.Exists(path), Is.True, "не найден исходник: " + path);
        return File.ReadAllText(path);
    }
}
