using System;
using System.IO;
using System.Linq;
using RPA.Entities;
using RPA.Enums;
using RPA.VsProject;

namespace AiRpaStudio.Tests;

public class VsProjectLoaderTests
{
    private const string SampleSln =
        "Microsoft Visual Studio Solution File, Format Version 12.00\r\n" +
        "Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"MyLib\", \"MyLib\\MyLib.csproj\", \"{11111111-1111-1111-1111-111111111111}\"\r\n" +
        "EndProject\r\n";

    private const string SampleCsproj =
        "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\r\n" +
        "  <PropertyGroup>\r\n" +
        "    <AssemblyName>MyLib</AssemblyName>\r\n" +
        "    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\r\n" +
        "  </PropertyGroup>\r\n" +
        "  <ItemGroup>\r\n" +
        "    <XamlAppDef Include=\"Activity1.xaml\" />\r\n" +
        "  </ItemGroup>\r\n" +
        "</Project>";

    [Test]
    public void LoadSolution_BuildsSolutionWithProjectNode()
    {
        string root = Path.Combine(Path.GetTempPath(), "vs_load_" + Guid.NewGuid().ToString("N"));
        string sln = Path.Combine(root, "Sample.sln");
        string projDir = Path.Combine(root, "MyLib");
        Directory.CreateDirectory(projDir);
        File.WriteAllText(sln, SampleSln);
        File.WriteAllText(Path.Combine(projDir, "MyLib.csproj"), SampleCsproj);
        File.WriteAllText(Path.Combine(projDir, "Activity1.xaml"), "<Activity/>");
        try
        {
            var node = VsProjectLoader.LoadSolution(sln);

            Assert.That(node.FSNodeType, Is.EqualTo(FSNodeType.Solution));
            Assert.That(node.Name, Is.EqualTo("Sample"));
            Assert.That(node.Childs.Count, Is.EqualTo(1));

            var project = node.Childs[0];
            Assert.That(project.FSNodeType, Is.EqualTo(FSNodeType.VsProject));
            Assert.That(project.Name, Is.EqualTo("MyLib"));
            Assert.That(project.Childs.Any(c => c.FSNodeType == FSNodeType.File && c.Name == "Activity1.xaml"), Is.True);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadProject_BuildsVsProjectNode()
    {
        string root = Path.Combine(Path.GetTempPath(), "vs_load_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string csproj = Path.Combine(root, "MyLib.csproj");
        File.WriteAllText(csproj, SampleCsproj);
        File.WriteAllText(Path.Combine(root, "Activity1.xaml"), "<Activity/>");
        try
        {
            var node = VsProjectLoader.LoadProject(csproj);

            Assert.That(node.FSNodeType, Is.EqualTo(FSNodeType.VsProject));
            Assert.That(node.Name, Is.EqualTo("MyLib"));
            Assert.That(node.Childs.Any(c => c.FSNodeType == FSNodeType.File && c.Name == "Activity1.xaml"), Is.True);
            Assert.That(node.Childs.Any(c => c.Name == "MyLib.csproj"), Is.False);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadProject_ForVbproj_BuildsVsProjectNode()
    {
        string root = Path.Combine(Path.GetTempPath(), "vs_load_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string vbproj = Path.Combine(root, "MyVbLib.vbproj");
        File.WriteAllText(vbproj,
            "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\r\n" +
            "  <PropertyGroup>\r\n" +
            "    <AssemblyName>MyVbLib</AssemblyName>\r\n" +
            "    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\r\n" +
            "  </PropertyGroup>\r\n" +
            "  <ItemGroup>\r\n" +
            "    <XamlAppDef Include=\"Activity1.xaml\" />\r\n" +
            "  </ItemGroup>\r\n" +
            "</Project>");
        File.WriteAllText(Path.Combine(root, "Activity1.xaml"), "<Activity/>");
        try
        {
            var node = VsProjectLoader.LoadProject(vbproj);

            Assert.That(node.FSNodeType, Is.EqualTo(FSNodeType.VsProject));
            Assert.That(node.Name, Is.EqualTo("MyVbLib"));
            Assert.That(node.Childs.Any(c => c.FSNodeType == FSNodeType.File && c.Name == "Activity1.xaml"), Is.True);
            Assert.That(node.Childs.Any(c => c.Name == "MyVbLib.vbproj"), Is.False);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadProject_AddsReferencesNodeWithDependencies()
    {
        string root = Path.Combine(Path.GetTempPath(), "vs_load_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string csproj = Path.Combine(root, "MyLib.csproj");
        File.WriteAllText(csproj,
            "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\r\n" +
            "  <PropertyGroup>\r\n" +
            "    <AssemblyName>MyLib</AssemblyName>\r\n" +
            "    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\r\n" +
            "  </PropertyGroup>\r\n" +
            "  <ItemGroup>\r\n" +
            "    <PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />\r\n" +
            "    <Reference Include=\"System.Activities\" />\r\n" +
            "    <ProjectReference Include=\"..\\Other\\Other.csproj\" />\r\n" +
            "  </ItemGroup>\r\n" +
            "</Project>");
        try
        {
            var node = VsProjectLoader.LoadProject(csproj);

            FSNode references = node.Childs.FirstOrDefault(c => c.FSNodeType == FSNodeType.References);
            Assert.That(references, Is.Not.Null, "у VS-проекта должен быть узел References");
            Assert.That(references.Name, Is.EqualTo("References"));
            Assert.That(references.Childs.All(c => c.FSNodeType == FSNodeType.Reference), Is.True);
            Assert.That(references.Childs.All(c => string.IsNullOrEmpty(c.RuntimeFullPath)), Is.True,
                "зависимости — виртуальные узлы без файла на диске");

            Assert.That(references.Childs.Any(c => c.Name == "Newtonsoft.Json (13.0.3)"), Is.True,
                "PackageReference попадает в References с версией");
            Assert.That(references.Childs.Any(c => c.Name == "System.Activities"), Is.True,
                "Reference Include попадает в References");
            Assert.That(references.Childs.Any(c => c.Name == "Other"), Is.True,
                "ProjectReference попадает в References по имени файла проекта");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadProject_WithoutDependencies_StillHasReferencesNode()
    {
        string root = Path.Combine(Path.GetTempPath(), "vs_load_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string csproj = Path.Combine(root, "MyLib.csproj");
        File.WriteAllText(csproj, SampleCsproj);
        File.WriteAllText(Path.Combine(root, "Activity1.xaml"), "<Activity/>");
        try
        {
            var node = VsProjectLoader.LoadProject(csproj);

            FSNode references = node.Childs.FirstOrDefault(c => c.FSNodeType == FSNodeType.References);
            Assert.That(references, Is.Not.Null, "узел References есть даже без зависимостей");
            Assert.That(references.Name, Is.EqualTo("References"));
            Assert.That(references.Childs, Is.Empty);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
    [Test]
    public void LoadProject_LegacyPackageHintPath_DoesNotDuplicateReference()
    {
        string root = Path.Combine(Path.GetTempPath(), "vs_load_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string csproj = Path.Combine(root, "MyLib.csproj");
        File.WriteAllText(csproj,
            "<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">" +
            "  <PropertyGroup><TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion></PropertyGroup>" +
            "  <ItemGroup>" +
            "    <Reference Include=\"System\" />" +
            "    <Reference Include=\"X\"><HintPath>packages\\X.1.0.0\\lib\\net472\\X.dll</HintPath></Reference>" +
            "    <Reference Include=\"External\"><HintPath>..\\packages\\External.1.0.0\\lib\\net472\\External.dll</HintPath></Reference>" +
            "  </ItemGroup>" +
            "</Project>");
        File.WriteAllText(Path.Combine(root, "packages.config"),
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><packages>" +
            "<package id=\"X\" version=\"1.0.0\" targetFramework=\"net472\" /></packages>");
        try
        {
            var node = VsProjectLoader.LoadProject(csproj);
            FSNode references = node.Childs.FirstOrDefault(c => c.FSNodeType == FSNodeType.References);
            Assert.That(references, Is.Not.Null);

            var names = references.Childs.Select(c => c.Name).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(names, Does.Contain("X (1.0.0)"), "пакет из packages.config показывается с версией");
                Assert.That(names, Does.Contain("System"), "обычная ссылка без HintPath остаётся");
                Assert.That(names, Does.Contain("External"), "ссылка на ..\\packages не фильтруется");
                Assert.That(names, Does.Not.Contain("X"), "автоссылка packages\\ не должна дублировать пакет");
            });
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

}
