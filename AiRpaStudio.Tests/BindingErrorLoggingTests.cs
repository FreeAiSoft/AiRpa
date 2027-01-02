using System.Text.RegularExpressions;
using RPA.Logging;

namespace AiRpaStudio.Tests;

/// <summary>
/// Стражи диагностики WPF-привязок (<c>AiRpaStudio\Logging\BindingErrorLogListener.cs</c>, раунд 2
/// плана <c>Designer_EmptyState_Fix_Plan.md</c>): ошибки <c>System.Windows.Data</c> обязаны попадать
/// в <c>log.txt</c> — без них причина «условие показа заглушки не сработало» по журналу не читается.
/// Логгирование не имеет права ни мусорить повторами, ни заваливать журнал.
/// </summary>
public class BindingErrorLoggingTests
{
    private const string BindingError =
        "System.Windows.Data Error: 40 : BindingExpression path error: 'IsDesignerEmpty' property not found " +
        "on 'object' ''LayoutDocumentPaneControl'";

    [Test]
    public void Record_WritesBindingErrorToLog_OncePerMessage()
    {
        WithLogFile(logFile =>
        {
            var listener = new BindingErrorLogListener();

            listener.Record(BindingError);
            listener.Record(BindingError);
            listener.Record(BindingError);

            string text = File.ReadAllText(logFile);
            Assert.Multiple(() =>
            {
                Assert.That(Regex.Matches(text, Regex.Escape("IsDesignerEmpty")).Count, Is.EqualTo(1),
                    "одна и та же ошибка привязки пишется в журнал один раз: она повторяется на каждой отрисовке");
                Assert.That(text, Does.Contain(BindingErrorLogListener.LogPrefix),
                    "строки слушателя помечены префиксом — по нему ищем ошибки привязок в log.txt");
            });
        });
    }

    [Test]
    public void Record_KeepsMultiLineMessageInOneLogEntry()
    {
        WithLogFile(logFile =>
        {
            var listener = new BindingErrorLogListener();

            listener.WriteLine("System.Windows.Data Error: 40 : BindingExpression path error\r\n" +
                               "    target element is 'LayoutDocumentPaneControl'\r\n" +
                               "    property is 'DataContext.IsDesignerEmpty'");

            string text = File.ReadAllText(logFile);
            Assert.That(text, Does.Contain("BindingExpression path error"),
                "текст ошибки привязки обязан попасть в журнал");
            Assert.That(text, Does.Contain("target element is 'LayoutDocumentPaneControl'"),
                "подробности сообщения привязки обязаны попасть в журнал");
            Assert.That(text, Does.Contain(" | "),
                "многострочное сообщение привязки схлопывается в одну строку журнала");
        });
    }

    [Test]
    public void Record_StopsAfterLimit()
    {
        WithLogFile(logFile =>
        {
            var listener = new BindingErrorLogListener();

            for (int index = 0; index < BindingErrorLogListener.MaxMessages + 25; index++)
            {
                listener.Record("System.Windows.Data Error: " + index + " — сообщение-привязки");
            }

            string text = File.ReadAllText(logFile);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("System.Windows.Data Error: 0 — сообщение-привязки"),
                    "первые сообщения обязаны попасть в журнал");
                Assert.That(text, Does.Contain($"System.Windows.Data Error: {BindingErrorLogListener.MaxMessages - 1} — сообщение-привязки"),
                    "журнал заполняется до установленного лимита");
                Assert.That(Regex.Matches(text, "сообщение-привязки").Count,
                    Is.EqualTo(BindingErrorLogListener.MaxMessages),
                    "сверх лимита сообщения привязок в журнал не пишутся — журнал остаётся читаемым");
                Assert.That(text, Does.Contain("лимит"),
                    "читателю журнала сообщается, что сообщения привязок перестали писаться");
            });
        });
    }

    [Test]
    public void Install_WritesMarkerToLog()
    {
        WithLogFile(logFile =>
        {
            BindingErrorLogListener listener = BindingErrorLogListener.Install();

            Assert.That(listener, Is.Not.Null, "слушатель ошибок привязок обязан подключаться");
            Assert.That(File.ReadAllText(logFile), Does.Contain("слушатель ошибок WPF-привязок подключён"),
                "по журналу должно быть видно, что диагностика привязок включена");
        });
    }

    [Test]
    public void App_InstallsBindingErrorListener()
    {
        string app = Read(@"AiRpaStudio\App.xaml.cs");

        Assert.That(app, Does.Contain("BindingErrorLogListener.Install();"),
            "слушатель ошибок привязок подключается один раз на старте студии (App) — иначе в log.txt " +
            "не будет ни одной ошибки WPF-привязки");
    }

    /// <summary>Выполняет проверку с отдельным файлом журнала, чтобы не портить рабочий <c>log.txt</c>.</summary>
    private static void WithLogFile(Action<string> test)
    {
        string previousLogFile = Log.LogFilePath;
        string logFile = Path.Combine(Path.GetTempPath(), $"binding-log-{Guid.NewGuid():N}.txt");

        Log.LogFilePath = logFile;
        try
        {
            test(logFile);
        }
        finally
        {
            Log.LogFilePath = previousLogFile;
            if (File.Exists(logFile))
            {
                File.Delete(logFile);
            }
        }
    }

    private static string Read(string relativePath)
    {
        string path = Path.Combine(FindRepositoryRoot(), relativePath);
        Assert.That(File.Exists(path), Is.True, $"не найден файл {relativePath}");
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
