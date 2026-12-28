using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Resources;
using RPA.Views;

namespace AiRpaStudio.Tests;

/// <summary>
/// Верхняя панель главного окна студии: иконка <c>airpa.ico</c> перед названием «AI-RPA».
/// <para>
/// Полоса заголовка главного окна своя (<c>Views\MainView.xaml</c>, строка сетки высотой 32,
/// системный caption отключён через <c>WindowChrome</c>), поэтому и иконка, и название рисуются
/// разметкой: до задачи там был один <c>TextBlock</c> с текстом «RPA».
/// </para>
/// <para>
/// Требования: слева вверху — иконка продукта 16×16 и надпись «AI-RPA» (иконка перед названием),
/// цвета — только ключи палитры (стражи <see cref="ThemeAcceptanceTests"/>), иконка — ресурс сборки
/// (<c>/AiRpaStudio;component/airpa.ico</c>), иначе <c>Image</c> не найдёт файл в рантайме.
/// </para>
/// </summary>
[Apartment(ApartmentState.STA)]
public class MainTitleBarTests
{
    private const string MainViewXaml = @"AiRpaStudio\Views\MainView.xaml";
    private const string StudioProject = @"AiRpaStudio\AiRpaStudio.csproj";
    private const string IconRelativePath = @"AiRpaStudio\airpa.ico";

    [Test]
    public void TitleBar_ShowsStudioIconAndProductName()
    {
        string xaml = ReadSource(MainViewXaml);

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Contain("Source=\"/AiRpaStudio;component/airpa.ico\""),
                "в полосе заголовка должна быть иконка airpa.ico (pack-URI сборки AiRpaStudio)");
            Assert.That(xaml, Does.Contain("Text=\"AI-RPA\""),
                "название продукта в полосе заголовка — AI-RPA");
            Assert.That(xaml, Does.Not.Contain("Text=\"RPA\""),
                "старая надпись «RPA» осталась: название меняется на AI-RPA целиком");
        });
    }

    [Test]
    public void TitleBar_IconStandsBeforeProductName()
    {
        string xaml = ReadSource(MainViewXaml);
        int icon = xaml.IndexOf("airpa.ico", StringComparison.Ordinal);
        int name = xaml.IndexOf("Text=\"AI-RPA\"", StringComparison.Ordinal);

        Assert.Multiple(() =>
        {
            Assert.That(icon, Is.GreaterThan(0), "иконка не найдена в MainView.xaml");
            Assert.That(name, Is.GreaterThan(0), "надпись «AI-RPA» не найдена в MainView.xaml");
            Assert.That(name, Is.GreaterThan(icon), "иконка обязана стоять ПЕРЕД названием «AI-RPA»");
        });
    }

    [Test]
    public void TitleBar_IconIsSixteenPixelsAndUsesPaletteForText()
    {
        string xaml = ReadSource(MainViewXaml);
        int iconStart = xaml.IndexOf("airpa.ico", StringComparison.Ordinal);
        int imageStart = xaml.LastIndexOf("<Image", iconStart, StringComparison.Ordinal);
        int imageEnd = xaml.IndexOf("/>", imageStart, StringComparison.Ordinal);
        Assert.That(imageStart, Is.GreaterThan(0), "иконка полосы заголовка должна быть элементом Image");
        Assert.That(imageEnd, Is.GreaterThan(imageStart), "не найден конец тега Image");

        string image = xaml.Substring(imageStart, imageEnd - imageStart);
        int nameStart = xaml.IndexOf("Text=\"AI-RPA\"", StringComparison.Ordinal);
        int textEnd = xaml.IndexOf("/>", nameStart, StringComparison.Ordinal);
        string text = xaml.Substring(nameStart, textEnd - nameStart);

        Assert.Multiple(() =>
        {
            Assert.That(image, Does.Contain("Width=\"16\""), "иконка полосы — 16×16, как глифы кнопок заголовка");
            Assert.That(image, Does.Contain("Height=\"16\""), "иконка полосы — 16×16, как глифы кнопок заголовка");
            Assert.That(text, Does.Contain("Studio.TitleBarForeground"),
                "текст названия — из палитры (Studio.TitleBarForeground)");
        });
    }

    [Test]
    public void StudioIcon_IsResourceOfStudioAssembly()
    {
        string project = ReadSource(StudioProject);

        Assert.Multiple(() =>
        {
            Assert.That(project, Does.Contain("<Resource Include=\"airpa.ico\" />"),
                "airpa.ico обязан быть ресурсом сборки: Image читает его по pack-URI");
            Assert.That(project, Does.Not.Contain("<Content Include=\"airpa.ico\""),
                "Content не подходит: файл не копируется в выходную папку и не попадает в сборку");
            Assert.That(project, Does.Contain("<ApplicationIcon>airpa.ico</ApplicationIcon>"),
                "иконка exe/панели задач должна остаться airpa.ico");
        });
    }

    [Test]
    public void StudioIcon_LoadsFromPackUri()
    {
        // Тот же URI, что и в Image: проверяет, что ресурс действительно вшит в сборку студии.
        Assembly studio = typeof(MainView).Assembly;
        Assert.That(studio.GetName().Name, Is.EqualTo("AiRpaStudio"),
            "имя сборки в pack-URI должно совпадать с реальным AssemblyName");

        StreamResourceInfo resource = Application.GetResourceStream(new Uri("/AiRpaStudio;component/airpa.ico", UriKind.Relative));
        Assert.That(resource, Is.Not.Null, "по URI /AiRpaStudio;component/airpa.ico ресурс не найден");

        using (Stream stream = resource.Stream)
        {
            byte[] header = new byte[4];
            int read = stream.Read(header, 0, header.Length);
            Assert.Multiple(() =>
            {
                Assert.That(read, Is.EqualTo(4), "файл иконки пуст");
                Assert.That(header[0], Is.EqualTo(0), "сигнатура .ico: 00 00 01 00");
                Assert.That(header[1], Is.EqualTo(0), "сигнатура .ico: 00 00 01 00");
                Assert.That(header[2], Is.EqualTo(1), "сигнатура .ico: 00 00 01 00");
                Assert.That(header[3], Is.EqualTo(0), "сигнатура .ico: 00 00 01 00");
            });
        }
    }

    [Test]
    public void StudioIcon_FileExistsInProject()
    {
        string path = Path.Combine(FindRepositoryRoot(), IconRelativePath);
        Assert.That(File.Exists(path), Is.True, $"не найден файл иконки {IconRelativePath}");
    }

    private static string ReadSource(string relativePath)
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
