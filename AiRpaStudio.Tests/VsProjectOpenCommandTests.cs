namespace AiRpaStudio.Tests;

/// <summary>
/// Пункт меню «Файл → Открыть → Открыть VS-проект (.sln/.csproj)»: выбора «открыть в Visual Studio
/// или загрузить в студию» больше нет. Команда показывает обычный диалог выбора файла с фильтром по
/// типу файлов — как «Открыть проект» для нативного проекта — и грузит выбранный .sln/.csproj в
/// студию. Открыть решение в Visual Studio остаётся в контекстном меню дерева проекта и на двойном
/// клике по .sln/.csproj (`Main.CmdTryLoadFile`).
/// </summary>
public class VsProjectOpenCommandTests
{
    [Test]
    public void CmdVsOpenProject_UsesPlainFileDialogAndLoadsIntoStudio()
    {
        string body = MethodBody(ReadSource(@"AiRpaStudio\Models\Main.cs"), "public void CmdVsOpenProject()");

        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Contain("IOHelper.GetFilePath(VsProjectFileFilter)"),
                "файл проекта выбирается обычным диалогом с фильтром по типу файлов, как у «Открыть проект»");
            Assert.That(body, Does.Not.Contain("MvvmFactory.CreateWindow"),
                "отдельного окна с выбором «в VS или в студию» быть не должно");
            Assert.That(body, Does.Contain("CloseProject()"),
                "перед загрузкой проекта обязательна проверка несохранённых изменений");
            Assert.That(body, Does.Contain("LoadVsProjectIntoStudio("),
                "выбранный .sln/.csproj грузится в студию");
        });
    }

    [Test]
    public void VsProjectFileFilter_ListsVsProjectExtensions()
    {
        string filter = RPA.Models.Main.VsProjectFileFilter;

        Assert.Multiple(() =>
        {
            Assert.That(filter, Does.Contain("*.sln"), "в фильтре нет решений");
            Assert.That(filter, Does.Contain("*.csproj"), "в фильтре нет C#-проектов");
            Assert.That(filter, Does.Contain("*.vbproj"),
                "IsVsProjectPath понимает .vbproj — фильтр обязан его предлагать");
            Assert.That(filter, Does.Contain("|"), "фильтр OpenFileDialog задаётся парой «описание|маска»");
        });
    }

    [Test]
    public void VsProjectOpenDialog_IsRemoved()
    {
        foreach (string relativePath in new[]
                 {
                     @"AiRpaStudio\Views\VsProjectOpenView.xaml",
                     @"AiRpaStudio\Views\VsProjectOpenView.xaml.cs",
                     @"AiRpaStudio\ViewModels\VsProjectOpenViewModel.cs",
                     @"AiRpaStudio\Models\VsProjectOpen.cs"
                 })
        {
            string path = Path.Combine(FindRepositoryRoot(), relativePath);

            Assert.That(File.Exists(path), Is.False,
                $"{relativePath}: окно выбора «в VS или в студию» удалено — не возвращать");
        }
    }

    [Test]
    public void MainMenu_OpenVsProject_IsWiredToCommand()
    {
        string xaml = ReadSource(@"AiRpaStudio\Views\MainView.xaml");

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Contain("{DynamicResource lang_main_open_vs_project}"),
                "пункт «Открыть VS-проект» в меню «Файл → Открыть» на месте");
            Assert.That(xaml, Does.Contain("CommandParameter=\"CmdVsOpenProject\""),
                "пункт меню обязан вызывать CmdVsOpenProject");
        });
    }

    private static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"не найден метод {signature}");

        int open = source.IndexOf('{', start);
        Assert.That(open, Is.GreaterThanOrEqualTo(0), $"не найдено тело метода {signature}");

        int depth = 0;
        for (int i = open; i < source.Length; i++)
        {
            if (source[i] == '{')
            {
                depth++;
            }
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source.Substring(open, i - open + 1);
                }
            }
        }

        Assert.Fail($"не закрыта скобка тела метода {signature}");
        return string.Empty;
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
