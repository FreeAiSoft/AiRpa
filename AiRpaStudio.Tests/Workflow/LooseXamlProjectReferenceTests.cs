using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

using AiRpaStudio.Tests.Design;
using NUnit.Framework;
using RPA.Core.Workflow;
using RPA.VsProject;

namespace AiRpaStudio.Tests.Workflow
{
    /// <summary>
    /// Регрессия «loose-конструктор не резолвит активности из &lt;ProjectReference&gt;».
    /// Робот может ссылаться на библиотеку активностей проектом (RPA-2 → Activities.Debug),
    /// а не NuGet-пакетом. Такие сборки обязаны собираться/загружаться в домен до
    /// десериализации XAML, иначе <c>clr-namespace:...;assembly=...</c> падает с
    /// <c>XamlObjectWriterException</c>.
    /// </summary>
    [TestFixture]
    public class LooseXamlProjectReferenceTests
    {
        [Test]
        public void EnsureDependenciesForXaml_LoadsProjectReferenceAssembly()
        {
            string root = FindRepositoryRoot();
            string rpa2 = Path.Combine(root, "RPA-2");
            string mainXaml = Path.Combine(rpa2, "Main.xaml");

            if (!VsProjectBuilder.FindMSBuild(RPA.Shared.Services.MsBuildToolchain.Auto).Found)
            {
                Assert.Ignore("MSBuild не найден — автосборка referenced-проекта пропущена.");
            }

            LooseXamlProjectService.EnsureDependenciesForXaml(mainXaml);

            bool loaded = AppDomain.CurrentDomain.GetAssemblies()
                .Any(assembly => !assembly.IsDynamic
                    && string.Equals(assembly.GetName().Name, "Activities.Debug", StringComparison.OrdinalIgnoreCase));

            Assert.That(loaded, Is.True,
                "EnsureDependenciesForXaml обязан загрузить сборку ProjectReference-проекта в домен");
        }
        [Test]
        public void FindProjectFile_FindsVbproj()
        {
            string dir = MakeTempDir();
            try
            {
                string vbproj = Path.Combine(dir, "Robot.vbproj");
                File.WriteAllText(vbproj, MinimalProject("Robot"));
                string xaml = Path.Combine(dir, "Main.xaml");
                File.WriteAllText(xaml, "<Activity />");

                Assert.That(LooseXamlProjectService.FindProjectFile(xaml), Is.EqualTo(vbproj),
                    "поиск проекта обязан находить VB WF-проект (RPA-2.vbproj), а не только *.csproj");
            }
            finally
            {
                TryDelete(dir);
            }
        }

        [Test]
        public void FindProjectReferences_ParsesProjectReferenceItems()
        {
            string dir = MakeTempDir();
            try
            {
                Directory.CreateDirectory(Path.Combine(dir, "Lib"));
                File.WriteAllText(Path.Combine(dir, "Lib", "Lib.csproj"), MinimalProject("Lib"));

                string robot = Path.Combine(dir, "Robot.csproj");
                File.WriteAllText(robot, CsprojWithProjectReference(@"Lib\Lib.csproj"));

                List<string> references = LooseXamlProjectService.FindProjectReferences(robot);

                Assert.That(references, Has.Count.EqualTo(1));
                Assert.That(references[0], Is.EqualTo(Path.GetFullPath(Path.Combine(dir, "Lib", "Lib.csproj"))),
                    "ProjectReference обязан преобразовываться в абсолютный путь к файлу проекта");
            }
            finally
            {
                TryDelete(dir);
            }
        }

        [Test]
        public void ResolveReferencedAssemblyPath_FindsBinDebugDll()
        {
            string dir = MakeTempDir();
            try
            {
                string binDebug = Path.Combine(dir, "bin", "Debug");
                Directory.CreateDirectory(binDebug);

                string csproj = Path.Combine(dir, "Lib.csproj");
                File.WriteAllText(csproj, MinimalProject("Lib"));

                string dll = Path.Combine(binDebug, "Lib.dll");
                File.WriteAllText(dll, "placeholder");

                Assert.That(LooseXamlProjectService.ResolveReferencedAssemblyPath(csproj, "Debug"), Is.EqualTo(dll),
                    "путь к собранной DLL обязан искаться в bin\\Debug referenced-проекта");
            }
            finally
            {
                TryDelete(dir);
            }
        }

        [Test]
        public void LoadAssemblyIntoDomain_DoesNotDuplicateLoadedAssembly()
        {
            Assembly loaded = typeof(LooseXamlProjectService).Assembly;
            Assert.That(string.IsNullOrWhiteSpace(loaded.Location), Is.False, "тестовая сборка должна быть на диске");

            Assembly first = LooseXamlProjectService.LoadAssemblyIntoDomain(loaded.Location);
            Assembly second = LooseXamlProjectService.LoadAssemblyIntoDomain(loaded.Location);

            Assert.Multiple(() =>
            {
                Assert.That(first, Is.Not.Null);
                Assert.That(second, Is.SameAs(first), "повторная загрузка не должна создавать второй экземпляр сборки");
                Assert.That(second, Is.SameAs(loaded), "уже загруженная сборка обязана возвращаться как есть");
            });
        }

        [Test]
        public void EnsureDependenciesForXaml_PreparesProjectReferencesBeforeLoad()
        {
            string service = ReadSource(@"AiRpaStudio\Core\Workflow\LooseXamlProjectService.cs");

            Assert.Multiple(() =>
            {
                Assert.That(service, Does.Contain("EnsureProjectReferencesForXaml(projectFile)"),
                    "loose-загрузчик обязан готовить ProjectReference-сборки до десериализации XAML");
                Assert.That(service, Does.Contain("VsProjectBuilder.Build(referencedProject, \"Debug\")"),
                    "отсутствующий/устаревший referenced-проект обязан собираться через VsProjectBuilder");
                Assert.That(service, Does.Contain("LoadAssemblyIntoDomain(assemblyPath)"),
                    "собранная DLL обязана загружаться в домен");
            });
        }

        [Test]
        public void LooseOpen_WithProjectReferenceActivity_Succeeds()
        {
            string root = FindRepositoryRoot();
            string activitiesDebug = Path.Combine(root, "Activities.Debug", "Activities.Debug.csproj");
            Assert.That(File.Exists(activitiesDebug), Is.True,
                "нет проекта Activities.Debug рядом с корнем репозитория: " + activitiesDebug);

            if (!VsProjectBuilder.FindMSBuild(RPA.Shared.Services.MsBuildToolchain.Auto).Found)
            {
                Assert.Ignore("MSBuild не найден — автосборка referenced-проекта пропущена.");
            }

            string dir = MakeTempDir();
            try
            {
                string csproj = Path.Combine(dir, "RpaProjectRef.csproj");
                File.WriteAllText(csproj, WfCsprojWithProjectReference(activitiesDebug));

                string mainXaml = Path.Combine(dir, "Main.xaml");
                File.WriteAllText(mainXaml, LoggerXaml());

                LooseOpenReport report = DesignerBenchProxy.Shared.LooseOpen(mainXaml, new[] { mainXaml });

                Assert.Multiple(() =>
                {
                    Assert.That(report.Error, Is.Null.Or.Empty,
                        "loose-загрузка с ProjectReference-активностью упала." + Environment.NewLine + report.Description);
                    Assert.That(report.LoadSucceeded, Is.True, report.Description);
                });
            }
            finally
            {
                TryDelete(dir);
            }
        }

        private static string WfCsprojWithProjectReference(string projectReferencePath)
        {
            return string.Join(Environment.NewLine,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>",
                "<Project ToolsVersion=\"15.0\" DefaultTargets=\"Build\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">",
                "  <PropertyGroup>",
                "    <Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>",
                "    <Platform Condition=\" '$(Platform)' == '' \">AnyCPU</Platform>",
                "    <ProjectGuid>{B7C0A0D1-2F3E-4A55-9C21-000000000777}</ProjectGuid>",
                "    <ProjectTypeGuids>{32f31d43-81cc-4c15-9de6-3fc5453562b6};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>",
                "    <OutputType>Library</OutputType>",
                "    <RootNamespace>RpaProjectRef</RootNamespace>",
                "    <AssemblyName>RpaProjectRef</AssemblyName>",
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
                "  <ItemGroup>",
                "    <ProjectReference Include=\"" + projectReferencePath + "\" />",
                "  </ItemGroup>",
                "  <Import Project=\"$(MSBuildToolsPath)\\Microsoft.CSharp.targets\" />",
                "</Project>");
        }

        private static string LoggerXaml()
        {
            return string.Join(Environment.NewLine,
                "<Activity x:Class=\"RpaProjectRef.Main\"",
                "          xmlns=\"http://schemas.microsoft.com/netfx/2009/xaml/activities\"",
                "          xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"",
                "          xmlns:adm=\"clr-namespace:Activities.Debug.Main;assembly=Activities.Debug\">",
                "  <Sequence>",
                "    <adm:Logger />",
                "  </Sequence>",
                "</Activity>");
        }

        private static string MinimalProject(string assemblyName)
        {
            return string.Join(Environment.NewLine,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>",
                "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">",
                "  <PropertyGroup>",
                "    <AssemblyName>" + assemblyName + "</AssemblyName>",
                "    <RootNamespace>" + assemblyName + "</RootNamespace>",
                "    <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>",
                "  </PropertyGroup>",
                "</Project>");
        }

        private static string CsprojWithProjectReference(string relativeProjectPath)
        {
            return string.Join(Environment.NewLine,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>",
                "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">",
                "  <PropertyGroup>",
                "    <AssemblyName>Robot</AssemblyName>",
                "    <RootNamespace>Robot</RootNamespace>",
                "    <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>",
                "  </PropertyGroup>",
                "  <ItemGroup>",
                "    <ProjectReference Include=\"" + relativeProjectPath + "\" />",
                "  </ItemGroup>",
                "</Project>");
        }

        private static string MakeTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "loose-project-ref-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void TryDelete(string directory)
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
                // Файл занят — каталог останется во временной папке.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);

            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AiRpa.sln")))
            {
                directory = directory.Parent;
            }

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
