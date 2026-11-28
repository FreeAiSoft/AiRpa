using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using AiRpaStudio.Tests.Design;
using NUnit.Framework;

namespace AiRpaStudio.Tests.Workflow
{
    /// <summary>
    /// Регрессия «внешняя NuGet-активность ломает loose-конструктор».
    /// Loose-путь открытия WF-проекта обязан подготовить зависимости пакетов
    /// (<c>NuGetActivityPaletteLoader.EnsureDependencies</c>) до десериализации XAML, иначе тип
    /// <c>clr-namespace:...;assembly=...</c> не резолвится и дизайнер падает с
    /// <c>XamlObjectWriterException</c>.
    /// </summary>
    [TestFixture]
    public class LooseXamlExternalActivityTests
    {
        [Test]
        public void LooseOpen_WithExternalPackageActivity_Succeeds()
        {
            string root = FindRepositoryRoot();
            string activityBin = Path.Combine(root, "Activities.ExternalActivitiyTest", "bin", "Debug");

            string[] packages =
            {
                "Activities.ExternalActivitiyTest",
                "ExternalTestCalc",
                "ExternalTestAdd",
                "ExternalTestSubtract",
                "ExternalTestMultiply",
                "ExternalTestDivide"
            };

            foreach (string package in packages)
            {
                if (!File.Exists(Path.Combine(activityBin, package + ".dll")))
                {
                    Assert.Ignore("Внешняя активность не собрана — соберите Activities.ExternalActivitiyTest перед прогоном.");
                }
            }

            string dir = MakeTempDir();
            try
            {
                foreach (string package in packages)
                {
                    string lib = Path.Combine(dir, "packages", package + ".1.0.0", "lib", "net472");
                    Directory.CreateDirectory(lib);
                    File.Copy(Path.Combine(activityBin, package + ".dll"), Path.Combine(lib, package + ".dll"));
                }

                File.WriteAllText(Path.Combine(dir, "RpaTest.csproj"), WfCsproj());
                File.WriteAllText(Path.Combine(dir, "packages.config"), PackagesConfig(packages));

                string mainXaml = Path.Combine(dir, "Main.xaml");
                File.WriteAllText(mainXaml, MainXaml());

                LooseOpenReport report = DesignerBenchProxy.Shared.LooseOpen(mainXaml, new[] { mainXaml });

                Assert.Multiple(() =>
                {
                    Assert.That(report.Error, Is.Null.Or.Empty,
                        "loose-загрузка с внешней активностью упала." + Environment.NewLine + report.Description);
                    Assert.That(report.LoadSucceeded, Is.True, report.Description);
                });
            }
            finally
            {
                TryDelete(dir);
            }
        }

        [Test]
        public void LooseXamlDocumentPersistenceService_EnsuresPackageDependenciesBeforeLoad()
        {
            string service = ReadSource(@"AiRpaStudio\Core\Workflow\LooseXamlDocumentPersistenceService.cs");
            string projectService = ReadSource(@"AiRpaStudio\Core\Workflow\LooseXamlProjectService.cs");

            Assert.Multiple(() =>
            {
                Assert.That(service, Does.Contain("LooseXamlProjectService.EnsureDependenciesForXaml(fileName)"),
                    "десериализация loose-XAML обязана готовить зависимости NuGet-пакетов до XamlServices.Load");
                Assert.That(projectService, Does.Contain("NuGetActivityPaletteLoader.EnsureDependencies(projectFile)"),
                    "подготовка зависимостей обязана идти через NuGetActivityPaletteLoader.EnsureDependencies");
            });
        }

        private static string WfCsproj()
        {
            return string.Join(Environment.NewLine,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>",
                "<Project ToolsVersion=\"15.0\" DefaultTargets=\"Build\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">",
                "  <PropertyGroup>",
                "    <Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>",
                "    <Platform Condition=\" '$(Platform)' == '' \">AnyCPU</Platform>",
                "    <ProjectGuid>{B7C0A0D1-2F3E-4A55-9C21-000000000999}</ProjectGuid>",
                "    <ProjectTypeGuids>{32f31d43-81cc-4c15-9de6-3fc5453562b6};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>",
                "    <OutputType>Library</OutputType>",
                "    <RootNamespace>RpaTest</RootNamespace>",
                "    <AssemblyName>RpaTest</AssemblyName>",
                "    <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>",
                "  </PropertyGroup>",
                "  <ItemGroup>",
                "    <Reference Include=\"System\" />",
                "    <Reference Include=\"System.Activities\" />",
                "    <Reference Include=\"System.Xaml\" />",
                "  </ItemGroup>",
                "  <ItemGroup>",
                "    <XamlAppDef Include=\"Main.xaml\">",
                "      <Generator>MSBuild:Compile</Generator>",
                "      <SubType>Designer</SubType>",
                "    </XamlAppDef>",
                "  </ItemGroup>",
                "  <Import Project=\"$(MSBuildToolsPath)\\Microsoft.CSharp.targets\" />",
                "</Project>");
        }

        private static string MainXaml()
        {
            return string.Join(Environment.NewLine,
                "<Activity x:Class=\"RpaTest.Main\"",
                "          xmlns=\"http://schemas.microsoft.com/netfx/2009/xaml/activities\"",
                "          xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"",
                "          xmlns:ae=\"clr-namespace:Activities.ExternalActivitiyTest;assembly=Activities.ExternalActivitiyTest\">",
                "  <Sequence>",
                "    <ae:TestLoadActivityAndRefs />",
                "  </Sequence>",
                "</Activity>");
        }

        private static string PackagesConfig(IEnumerable<string> packages)
        {
            IEnumerable<string> entries = packages.Select(package =>
                "  <package id=\"" + package + "\" version=\"1.0.0\" targetFramework=\"net472\" />");

            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<packages>\r\n"
                + string.Join("\r\n", entries)
                + "\r\n</packages>\r\n";
        }

        private static string MakeTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "loose-external-activity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void TryDelete(string directory)
        {
            try
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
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

            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AiRpa.sln")))
                directory = directory.Parent;

            Assert.That(directory, Is.Not.Null, "не найден корень репозитория (AiRpa.sln)");
            return directory.FullName;
        }

        private static string ReadSource(string relative)
        {
            string path = Path.Combine(FindRepositoryRoot(), relative);
            Assert.That(File.Exists(path), Is.True, "не найден исходник: " + path);
            return File.ReadAllText(path);
        }
    }
}
