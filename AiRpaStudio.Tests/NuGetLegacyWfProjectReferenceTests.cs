using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using NUnit.Framework;
using RPA.Shared.Services;
using RPA.NuGet.Models;
using RPA.NuGet.Services;
using RPA.VsProject;

namespace AiRpaStudio.Tests;

/// <summary>
/// Регрессия «установка пакета → ссылка в .csproj → сборка WF без XC1027».
/// После установки внешней активности в legacy-проект (<c>packages.config</c>) в <c>.csproj</c>
/// должна появиться ссылка с <c>HintPath</c>, иначе XAML-компилятор не находит тип активности и
/// сборка падает с <c>XC1027</c> («Could not find type ... in assembly ...»).
/// </summary>
[TestFixture]
public class NuGetLegacyWfProjectReferenceTests
{
    [Test]
    public void Save_IntoLegacyWfProject_AddsReferences_AndBuildsWithoutXamlTypeResolutionErrors()
    {
        string root = FindRepositoryRoot();
        string activityProject = Path.Combine(root, "Activities.ExternalActivitiyTest");
        string activityCsproj = Path.Combine(activityProject, "Activities.ExternalActivitiyTest.csproj");
        string activityBin = Path.Combine(activityProject, "bin", "Debug");

        Build(activityCsproj);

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
            Assert.That(File.Exists(Path.Combine(activityBin, package + ".dll")), Is.True,
                "в bin активности нет сборки " + package);
        }

        string dir = MakeTempDir();
        try
        {
            // Имитация распаковки пакетов, как это делает NuGetInstallService для packages.config-проекта.
            foreach (string package in packages)
            {
                string lib = Path.Combine(dir, "packages", package + ".1.0.0", "lib", "net472");
                Directory.CreateDirectory(lib);
                File.Copy(Path.Combine(activityBin, package + ".dll"), Path.Combine(lib, package + ".dll"));
            }

            string csproj = Path.Combine(dir, "RpaTest.csproj");
            File.WriteAllText(csproj, WfCsproj());
            File.WriteAllText(Path.Combine(dir, "Main.xaml"), MainXaml());
            File.WriteAllText(Path.Combine(dir, "packages.config"), PackagesConfig(packages));

            Assert.That(File.ReadAllText(csproj), Does.Not.Contain("Activities.ExternalActivitiyTest"),
                "до Save в csproj ещё нет ссылки на пакет");

            NuGetProjectPackages project = NuGetProjectConfig.Load(csproj);
            NuGetProjectConfig.Save(project);

            string projectXml = File.ReadAllText(csproj);
            Assert.Multiple(() =>
            {
                Assert.That(projectXml, Does.Contain("<Reference Include=\"Activities.ExternalActivitiyTest\">"));
                Assert.That(projectXml, Does.Contain(
                    "<HintPath>packages\\Activities.ExternalActivitiyTest.1.0.0\\lib\\net472\\Activities.ExternalActivitiyTest.dll</HintPath>"));
                Assert.That(projectXml, Does.Contain("<Reference Include=\"ExternalTestCalc\">"));
            });

            var log = new List<string>();
            VsBuildResult result = VsProjectBuilder.BuildWithToolchain(
                csproj, "Debug", MsBuildToolchain.Auto, log.Add, restore: false);

            Assert.That(result.Success, Is.True,
                "legacy WF-проект с внешней активностью не собрался: "
                + string.Join(Environment.NewLine, result.Errors.Take(10)) + Environment.NewLine
                + string.Join(Environment.NewLine, log.Take(20)));

            Assert.That(result.Output, Does.Not.Match(@"XC\d{4}"),
                "в выводе сборки не должно быть ошибок разрешения XAML-типов (XC1027/XC1031/XC1040)");
        }
        finally
        {
            TryDelete(dir);
        }
    }

    private static void Build(string csproj)
    {
        MsBuildLocation location = VsProjectBuilder.FindMSBuild(MsBuildToolchain.Auto);
        if (!location.Found)
            Assert.Ignore("MSBuild не найден — сборка эталона пропущена");

        var log = new List<string>();
        VsBuildResult result = VsProjectBuilder.BuildWithToolchain(
            csproj, "Debug", MsBuildToolchain.Auto, log.Add, restore: false);

        Assert.That(result.Success, Is.True,
            "сборка внешней активности не прошла: " + string.Join(Environment.NewLine, result.Errors.Take(10)));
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
            "  <PropertyGroup Condition=\" '$(Configuration)|$(Platform)' == 'Debug|AnyCPU' \">",
            "    <DebugSymbols>true</DebugSymbols>",
            "    <DebugType>full</DebugType>",
            "    <Optimize>false</Optimize>",
            "    <OutputPath>bin\\Debug\\</OutputPath>",
            "    <DefineConstants>DEBUG;TRACE</DefineConstants>",
            "  </PropertyGroup>",
            "  <ItemGroup>",
            "    <Reference Include=\"Microsoft.CSharp\" />",
            "    <Reference Include=\"System\" />",
            "    <Reference Include=\"System.Activities\" />",
            "    <Reference Include=\"System.Core\" />",
            "    <Reference Include=\"System.Xaml\" />",
            "    <Reference Include=\"System.Xml\" />",
            "    <Reference Include=\"System.Xml.Linq\" />",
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
        string dir = Path.Combine(Path.GetTempPath(), "nuget-wf-ref-" + Guid.NewGuid().ToString("N"));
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
            // Сборка держит файл — каталог останется во временной папке.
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
}
