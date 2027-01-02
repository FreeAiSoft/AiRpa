using System.IO;
using NUnit.Framework;

namespace AiRpaStudio.Tests;

/// <summary>
/// Стражи локализации верхнего меню студии: заголовки пунктов и тултипы
/// обязаны браться из ресурсов (<c>{DynamicResource lang_*}</c>), а не быть
/// зашитыми английскими строками, и все ключи должны присутствовать в обоих resx.
/// </summary>
public class MainMenuLocalizationTests
{
    private static readonly string[] TopMenuKeys =
    {
        "lang_main_file",
        "lang_main_new",
        "lang_main_new_process",
        "lang_main_new_vs_template",
        "lang_main_open_vs_project",
        "lang_main_load_project",
        "lang_main_recent_projects",
        "lang_main_add_activity",
        "lang_main_open",
        "lang_main_open_xaml",
        "lang_main_save",
        "lang_main_save_as",
        "lang_main_close_project",
        "lang_main_settings",
        "lang_main_save_layout",
        "lang_main_save_layout_tooltip",
        "lang_main_reset_layout",
        "lang_main_reset_layout_tooltip",
        "lang_main_load_layout",
        "lang_main_load_layout_tooltip",
        "lang_main_reset_caches",
        "lang_main_reset_caches_tooltip",
        "lang_main_start_script",
        "lang_main_start_script_tooltip",
        "lang_main_locals_provider_mode",
        "lang_main_locals_provider_mode_tooltip",
        "lang_main_tools",
        "lang_main_nuget_manager",
        "lang_main_check_activity_compat",
        "lang_main_locals",
        "lang_main_open_log",
        "lang_main_open_log_tooltip"
    };

    [Test]
    public void MainView_TopMenu_UsesLocalizedResources()
    {
        string xaml = ReadSource(@"AiRpaStudio\Views\MainView.xaml");

        Assert.Multiple(() =>
        {
            foreach (string key in TopMenuKeys)
            {
                Assert.That(xaml, Does.Contain($"{{DynamicResource {key}}}"),
                    $"верхнее меню не использует ключ {key}");
            }
        });
    }

    [Test]
    public void MainView_TopMenu_HasNoHardcodedEnglishCaptions()
    {
        string xaml = ReadSource(@"AiRpaStudio\Views\MainView.xaml");

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Not.Contain("Header=\"New process\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"Load project\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"Add new activity to project\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"Open\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"Save\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"Save As...\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"Close\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"Tools\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("Header=\"NuGet Package Manager\""), "заголовок не локализован");
            Assert.That(xaml, Does.Not.Contain("ToolTip=\"Save Workspace Layout\""), "тултип не локализован");
            Assert.That(xaml, Does.Not.Contain("ToolTip=\"Reset Workspace Layout\""), "тултип не локализован");
            Assert.That(xaml, Does.Not.Contain("ToolTip=\"Load Workspace Layout\""), "тултип не локализован");
            Assert.That(xaml, Does.Not.Contain("ToolTip=\"Clear optimization caches\""), "тултип не локализован");
            Assert.That(xaml, Does.Not.Contain("ToolTip=\"Choose the default start script\""), "тултип не локализован");
            Assert.That(xaml, Does.Not.Contain("ToolTip=\"Choose the Locals provider mode\""), "тултип не локализован");
        });
    }

    [Test]
    public void Resources_ContainTopMenuKeys()
    {
        string neutral = ReadSource(@"AiRpaStudio\Resources\Main.resx");
        string russian = ReadSource(@"AiRpaStudio\Resources\Main.ru-RU.resx");

        Assert.Multiple(() =>
        {
            foreach (string key in TopMenuKeys)
            {
                Assert.That(neutral, Does.Contain($"name=\"{key}\""), $"Main.resx: нет ключа {key}");
                Assert.That(russian, Does.Contain($"name=\"{key}\""), $"Main.ru-RU.resx: нет ключа {key}");
            }
        });
    }

    private static string ReadSource(string relativePath)
    {
        string path = Path.Combine(FindRepositoryRoot(), relativePath);
        Assert.That(File.Exists(path), Is.True, "не найден файл " + relativePath);
        return File.ReadAllText(path);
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
}
