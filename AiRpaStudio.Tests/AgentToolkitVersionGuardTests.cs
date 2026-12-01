using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AiRpaStudio.Tests;

/// <summary>
/// Стражи единой версии AgentToolkit: AgentToolkit.Wpf обязан задаваться той же версией, что и
/// AgentToolkit. Источник версии один — корневой Directory.Build.props (свойство $(AgentToolkitVersion)).
/// </summary>
public class AgentToolkitVersionGuardTests
{
    [Test]
    public void DirectoryBuildProps_DefinesSingleAgentToolkitVersion()
    {
        string path = Path.Combine(FindRepositoryRoot(), "Directory.Build.props");
        Assert.That(File.Exists(path), Is.True, "нет корневого Directory.Build.props");

        var document = XDocument.Parse(File.ReadAllText(path));
        XElement property = document.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "AgentToolkitVersion");

        Assert.That(property, Is.Not.Null, "Directory.Build.props должен объявлять AgentToolkitVersion");
        Assert.That(property.Value.Trim(), Is.EqualTo("1.24.1.20"),
            "единая версия AgentToolkit должна быть зафиксирована (floating 1.* ломает restore при недоступном nuget.org)");
    }

    [Test]
    public void SdkProjects_ReferenceAgentToolkitThroughSingleProperty()
    {
        string root = FindRepositoryRoot();
        string[] projects = { @"RPA.Shared\RPA.Shared.csproj", @"RPA.Chat\RPA.Chat.csproj" };
        var problems = new List<string>();

        foreach (string relative in projects)
        {
            string text = File.ReadAllText(Path.Combine(root, relative));
            foreach (Match match in Regex.Matches(text,
                         @"<PackageReference\s+Include=""(?<id>AgentToolkit(?:\.Wpf)?)""\s+Version=""(?<version>[^""]+)""\s*/>"))
            {
                if (!string.Equals(match.Groups["version"].Value, "$(AgentToolkitVersion)", StringComparison.Ordinal))
                    problems.Add($"{relative}: {match.Groups["id"].Value} -> {match.Groups["version"].Value}");
            }
        }

        Assert.That(problems, Is.Empty,
            "все ссылки на AgentToolkit/AgentToolkit.Wpf обязаны использовать $(AgentToolkitVersion): "
            + string.Join(", ", problems));
    }

    [Test]
    public void ChatProject_DeclaresBothPackagesWithSameProperty()
    {
        string text = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "RPA.Chat", "RPA.Chat.csproj"));

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain(@"<PackageReference Include=""AgentToolkit"" Version=""$(AgentToolkitVersion)"" />"),
                "RPA.Chat должен ссылаться на AgentToolkit через $(AgentToolkitVersion)");
            Assert.That(text, Does.Contain(@"<PackageReference Include=""AgentToolkit.Wpf"" Version=""$(AgentToolkitVersion)"" />"),
                "RPA.Chat должен ссылаться на AgentToolkit.Wpf через $(AgentToolkitVersion)");
        });
    }

    [Test]
    public void RestoredAssets_ResolveAgentToolkitAndWpfToSameVersion()
    {
        string assetsPath = Path.Combine(FindRepositoryRoot(), "RPA.Chat", "obj", "project.assets.json");
        if (!File.Exists(assetsPath))
        {
            Assert.Ignore("нет RPA.Chat\\obj\\project.assets.json — выполните restore перед проверкой резолва");
            return;
        }

        JObject root = JObject.Parse(File.ReadAllText(assetsPath));
        JObject libraries = root["libraries"] as JObject;
        Assert.That(libraries, Is.Not.Null, "project.assets.json не содержит section libraries");

        string agentVersion = ResolvedVersion(libraries, "AgentToolkit");
        string wpfVersion = ResolvedVersion(libraries, "AgentToolkit.Wpf");

        Assert.Multiple(() =>
        {
            Assert.That(agentVersion, Is.Not.Null, "AgentToolkit не найден в project.assets.json");
            Assert.That(wpfVersion, Is.Not.Null, "AgentToolkit.Wpf не найден в project.assets.json");
            Assert.That(wpfVersion, Is.EqualTo(agentVersion),
                "AgentToolkit и AgentToolkit.Wpf должны резолвиться в одну версию");
        });
    }

    private static string ResolvedVersion(JObject libraries, string packageId)
    {
        return libraries.Properties()
            .Select(p => p.Name)
            .Where(name => name.StartsWith(packageId + "/", StringComparison.Ordinal))
            .Select(name => name.Substring(packageId.Length + 1))
            .FirstOrDefault();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AiRpa.sln")))
            directory = directory.Parent;

        Assert.That(directory, Is.Not.Null, "не найден корень репозитория (AiRpa.sln)");
        return directory.FullName;
    }
}
