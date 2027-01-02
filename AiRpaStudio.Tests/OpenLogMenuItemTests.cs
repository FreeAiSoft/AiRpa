using System;
using System.IO;
using NUnit.Framework;
using RPA.Core.Services;
using RPA.Logging;

namespace AiRpaStudio.Tests;

/// <summary>
/// Пункт меню «Инструменты → Открыть лог».
/// Проверяется три вещи: (1) открывается ровно тот файл, в который пишет студия
/// (<see cref="Log.ResolveLogFilePath"/> разрешает относительный <c>log.txt</c> от папки приложения —
/// так же, как NLog: <c>${basedir}/log.txt</c>), (2) файл открывается приложением, назначенным в ОС
/// для этого типа файлов (оболочка Windows, а не зашитый путь к Notepad++), (3) пункт объявлен именно
/// в меню «Инструменты» и его заголовок локализован.
/// </summary>
[TestFixture]
[NonParallelizable]
public class OpenLogMenuItemTests
{
    private string _previousLogFilePath;
    private Action<string> _previousShellStart;

    [SetUp]
    public void SetUp()
    {
        _previousLogFilePath = Log.LogFilePath;
        _previousShellStart = LogFileLauncher.ShellStart;
    }

    [TearDown]
    public void TearDown()
    {
        Log.LogFilePath = _previousLogFilePath;
        LogFileLauncher.ShellStart = _previousShellStart;
    }

    [Test]
    public void ResolveLogFilePath_RelativeDefault_PointsToApplicationFolder()
    {
        Log.LogFilePath = "log.txt";

        string path = LogFileLauncher.ResolveLogFilePath();

        Assert.That(path, Is.EqualTo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log.txt")),
            "относительный log.txt обязан разрешаться от папки приложения — там же лежит лог NLog (${basedir}/log.txt)");
    }

    [Test]
    public void ResolveLogFilePath_RootedPath_IsKeptAsIs()
    {
        string rooted = Path.Combine(Path.GetTempPath(), $"rooted-log-{Guid.NewGuid():N}.txt");
        Log.LogFilePath = rooted;

        string path = LogFileLauncher.ResolveLogFilePath();

        Assert.That(path, Is.EqualTo(rooted), "абсолютный путь журнала (например, заданный тестами) не подменяется");
    }

    [Test]
    public void LogWrite_AndOpenedLogFile_AreTheSameFile()
    {
        // Относительное имя: и запись (Log.Write), и открытие из меню обязаны попасть в один файл.
        string fileName = $"open-log-test-{Guid.NewGuid():N}.txt";
        Log.LogFilePath = fileName;
        string expected = LogFileLauncher.ResolveLogFilePath();

        try
        {
            Log.Write("проверка: запись журнала и открытие из меню указывают на один файл");

            Assert.That(File.Exists(expected), Is.True,
                $"журнал не появился по пути, который открывает меню: {expected}");
        }
        finally
        {
            if (File.Exists(expected))
            {
                File.Delete(expected);
            }
        }
    }

    [Test]
    public void Open_WhenLogMissing_ReturnsFileMissing_AndDoesNotStartShell()
    {
        Log.LogFilePath = Path.Combine(Path.GetTempPath(), $"missing-log-{Guid.NewGuid():N}.txt");
        bool shellStarted = false;
        LogFileLauncher.ShellStart = _ => shellStarted = true;

        LogOpenResult result = LogFileLauncher.Open(out string logFilePath, out Exception error);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(LogOpenResult.FileMissing));
            Assert.That(logFilePath, Is.EqualTo(Log.LogFilePath), "в сообщении об отсутствии файла нужен его полный путь");
            Assert.That(error, Is.Null);
            Assert.That(shellStarted, Is.False, "отсутствующий файл нельзя передавать оболочке");
        });
    }

    [Test]
    public void Open_WhenLogExists_StartsItThroughOsAssociation()
    {
        string logFile = Path.Combine(Path.GetTempPath(), $"open-log-{Guid.NewGuid():N}.txt");
        File.WriteAllText(logFile, "журнал студии");
        Log.LogFilePath = logFile;
        string startedPath = null;
        LogFileLauncher.ShellStart = path => startedPath = path;

        try
        {
            LogOpenResult result = LogFileLauncher.Open(out string logFilePath, out Exception error);

            Assert.Multiple(() =>
            {
                Assert.That(result, Is.EqualTo(LogOpenResult.Opened));
                Assert.That(logFilePath, Is.EqualTo(logFile));
                Assert.That(error, Is.Null);
                Assert.That(startedPath, Is.EqualTo(logFile), "оболочке передаётся путь именно к открытому log.txt");
            });
        }
        finally
        {
            File.Delete(logFile);
        }
    }

    [Test]
    public void Open_WhenShellThrows_ReturnsFailed_AndWritesFullExceptionToLog()
    {
        string logFile = Path.Combine(Path.GetTempPath(), $"open-log-fail-{Guid.NewGuid():N}.txt");
        File.WriteAllText(logFile, string.Empty);
        Log.LogFilePath = logFile;
        LogFileLauncher.ShellStart = _ => throw new InvalidOperationException("для .txt не назначено приложение");

        try
        {
            LogOpenResult result = LogFileLauncher.Open(out string logFilePath, out Exception error);

            string written = File.ReadAllText(logFile);

            Assert.Multiple(() =>
            {
                Assert.That(result, Is.EqualTo(LogOpenResult.Failed));
                Assert.That(logFilePath, Is.EqualTo(logFile));
                Assert.That(error, Is.Not.Null, "исключение возвращается вызывающему, чтобы показать его окном ошибки");
                Assert.That(written, Does.Contain("InvalidOperationException"), "в журнал пишется полное исключение");
                Assert.That(written, Does.Contain("не назначено приложение"));
            });
        }
        finally
        {
            File.Delete(logFile);
        }
    }

    [Test]
    public void ToolsMenu_ContainsLocalizedOpenLogItem()
    {
        string xaml = ReadSource(@"AiRpaStudio\Views\MainView.xaml");

        int toolsStart = xaml.IndexOf("{DynamicResource lang_main_tools}", StringComparison.Ordinal);
        Assert.That(toolsStart, Is.GreaterThanOrEqualTo(0), "в главном окне не найдено меню «Инструменты»");

        int toolsEnd = xaml.IndexOf("\n                </MenuItem>", toolsStart, StringComparison.Ordinal);
        Assert.That(toolsEnd, Is.GreaterThan(toolsStart), "не найден конец меню «Инструменты»");
        string toolsMenu = xaml.Substring(toolsStart, toolsEnd - toolsStart);

        Assert.Multiple(() =>
        {
            Assert.That(toolsMenu, Does.Contain("Click=\"OpenLogMenuItem_Click\""),
                "пункт «Открыть лог» обязан быть в меню «Инструменты»");
            Assert.That(toolsMenu, Does.Contain("{DynamicResource lang_main_open_log}"),
                "заголовок пункта «Открыть лог» берётся из ресурсов");
        });
    }

    [Test]
    public void MainView_OpenLogHandler_UsesLauncherAndOsAssociation()
    {
        string codeBehind = ReadSource(@"AiRpaStudio\Views\MainView.xaml.cs");

        Assert.Multiple(() =>
        {
            Assert.That(codeBehind, Does.Contain("private void OpenLogMenuItem_Click"),
                "обработчик пункта меню «Открыть лог» должен существовать");
            Assert.That(codeBehind, Does.Contain("LogFileLauncher.Open"),
                "обработчик обязан открывать журнал через LogFileLauncher");
            Assert.That(codeBehind, Does.Not.Contain("notepad++"),
                "журнал открывается приложением, назначенным в ОС, а не зашитым путём к Notepad++");
        });
    }

    [Test]
    public void OpenLogResources_Exist_InBothLanguages()
    {
        string neutral = ReadSource(@"AiRpaStudio\Resources\Main.resx");
        string russian = ReadSource(@"AiRpaStudio\Resources\Main.ru-RU.resx");

        Assert.Multiple(() =>
        {
            foreach (string key in new[] { "lang_main_open_log", "lang_main_open_log_tooltip", "lang_msg_log_file_not_found" })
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
