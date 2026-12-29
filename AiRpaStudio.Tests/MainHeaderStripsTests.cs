using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace AiRpaStudio.Tests;

/// <summary>
/// Фон и линии разграничения шапки главного окна (макет).
/// <para>
/// Макет2 (2720×1530, измерено): заголовок #202020, строка меню #1F2229, hairline #393C45,
/// блок кнопок #1B1C21 (темнее строки меню), hairline #383C44, разделители групп #3C3F46
/// высотой 27 px. Роли: у полос свои токены шапки (<c>Studio.TitleBarBackground</c> /
/// <c>Studio.MenuBackground</c> / <c>Studio.ToolbarBackground</c>), линии — hairline
/// <c>Studio.Separator</c> (контраст к полосам 21…27 уровней против 25…30 в макете).
/// </para>
/// <para>
/// Линия обязана идти от кромки до кромки окна, поэтому у полосы нет горизонтальных отступов:
/// отступ слева остаётся у содержимого (меню, тулбар), а не у рамки.
/// </para>
/// </summary>
public class MainHeaderStripsTests
{
    private const string MainViewXaml = @"AiRpaStudio\Views\MainView.xaml";

    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Test]
    public void HeaderStrips_SplitByHairlineUnderMenuAndToolbar()
    {
        XDocument document = LoadMainView();

        var withHairline = new[]
        {
            ("MenuStrip", "Studio.MenuBackground"),
            ("ToolbarStrip", "Studio.ToolbarBackground")
        };

        Assert.Multiple(() =>
        {
            foreach ((string name, string backgroundKey) in withHairline)
            {
                XElement strip = FindByName(document, name);
                Assert.That(strip, Is.Not.Null, $"не найдена полоса шапки {name}");
                Assert.That(strip.Name.LocalName, Is.EqualTo("Border"),
                    $"{name}: линию рисует Border вокруг содержимого полосы");
                Assert.That((string)strip.Attribute("BorderBrush"),
                    Is.EqualTo("{DynamicResource Studio.Separator}"),
                    $"{name}: нижняя линия — hairline палитры (в макете #383C44/#393C45)");
                Assert.That((string)strip.Attribute("BorderThickness"), Is.EqualTo("0,0,0,1"),
                    $"{name}: линия только снизу, толщиной 1 px");
                Assert.That((string)strip.Attribute("Background"), Is.EqualTo($"{{DynamicResource {backgroundKey}}}"),
                    $"{name}: фон полосы обязан быть алиасом палитры");
            }
        });
    }

    [Test]
    public void TitleBarStrip_HasNoBottomLine_ColourStepSeparatesItFromMenuStrip()
    {
        XDocument document = LoadMainView();
        XElement strip = FindByName(document, "TitleBarStrip");
        Assert.That(strip, Is.Not.Null, "не найдена полоса заголовка");

        Assert.Multiple(() =>
        {
            Assert.That((string)strip.Attribute("Background"),
                Is.EqualTo("{DynamicResource Studio.TitleBarBackground}"),
                "фон полосы заголовка — алиас палитры (Surface)");
            Assert.That(strip.Attribute("BorderThickness"), Is.Null,
                "в макете под заголовком линии нет — границу с шапкой даёт смена фона");
            Assert.That(strip.Attribute("BorderBrush"), Is.Null,
                "рамка заголовка не нужна: линию рисуют полосы меню и кнопок");
        });
    }

    [Test]
    public void HeaderStrips_SpanFullWindowWidth()
    {
        XDocument document = LoadMainView();

        Assert.Multiple(() =>
        {
            foreach (string name in new[] { "TitleBarStrip", "MenuStrip", "ToolbarStrip" })
            {
                XElement strip = FindByName(document, name);
                Assert.That(strip, Is.Not.Null, $"не найдена полоса шапки {name}");
                Assert.That(strip.Attribute("Margin"), Is.Null,
                    $"{name}: горизонтальный отступ срезал бы линию — отступ задаёт содержимое полосы");
            }
        });
    }

    [Test]
    public void HeaderStrips_AreRootGridChildrenTopDown()
    {
        XDocument document = LoadMainView();
        XElement rootGrid = FindByName(document, "RootGrid");
        Assert.That(rootGrid, Is.Not.Null, "не найдена RootGrid главного окна");

        string[] names = { "TitleBarStrip", "MenuStrip", "ToolbarStrip" };
        Assert.Multiple(() =>
        {
            for (int row = 0; row < names.Length; row++)
            {
                XElement strip = FindByName(document, names[row]);
                Assert.That(strip, Is.Not.Null, $"не найдена полоса шапки {names[row]}");
                Assert.That(strip.Parent, Is.EqualTo(rootGrid),
                    $"{names[row]}: полоса обязана быть дочерней строкой RootGrid");
                Assert.That((string)strip.Attribute("Grid.Row"),
                    Is.EqualTo(row.ToString()),
                    $"{names[row]}: полоса обязана стоять в строке {row} (заголовок -> меню -> кнопки)");
            }
        });
    }

    [Test]
    public void TitleBarStrip_KeepsWindowDragAndChromeHitTest()
    {
        XDocument document = LoadMainView();
        XElement strip = FindByName(document, "TitleBarStrip");
        Assert.That(strip, Is.Not.Null, "не найдена полоса заголовка");

        Assert.Multiple(() =>
        {
            Assert.That((string)strip.Attribute("MouseLeftButtonDown"), Is.EqualTo("TitleBar_MouseLeftButtonDown"),
                "перетаскивание окна за полосу заголовка должно сохраниться");
            Assert.That((string)strip.Attribute("MouseMove"), Is.EqualTo("TitleBar_MouseMove"),
                "перетаскивание развёрнутого окна должно сохраниться");
            Assert.That((string)strip.Attribute("MouseLeftButtonUp"), Is.EqualTo("TitleBar_MouseLeftButtonUp"),
                "отпускание кнопки обязано снимать захват мыши");
            Assert.That(strip.Attributes().Any(a => a.Name.LocalName == "WindowChrome.IsHitTestVisibleInChrome"),
                Is.True, "полоса заголовка обязана остаться доступной для мыши при WindowChrome");
        });
    }

    [Test]
    public void ToolbarSeparators_UseOwnHairlineStyle()
    {
        XDocument document = LoadMainView();
        XElement strip = FindByName(document, "ToolbarStrip");
        Assert.That(strip, Is.Not.Null, "не найдена полоса кнопок");

        XElement toolbar = strip.Descendants(Presentation + "ToolBar").FirstOrDefault();
        Assert.That(toolbar, Is.Not.Null, "в полосе кнопок не найден ToolBar");

        bool hasSeparatorStyle = toolbar
            .Elements(Presentation + "ToolBar.Resources")
            .Elements(Presentation + "Style")
            .Any(style => (string)style.Attribute(XName.Get("Key", Xaml.NamespaceName))
                           == "{x:Static ToolBar.SeparatorStyleKey}");

        Assert.That(hasSeparatorStyle, Is.True,
            "разделители групп тулбара обязаны иметь свой стиль (родной шаблон ToolBar.SeparatorStyleKey " +
            "рисует системную рамку и не слушает Foreground)");

        foreach (XElement separator in toolbar.Descendants(Presentation + "Separator"))
        {
            Assert.Multiple(() =>
            {
                Assert.That(separator.Attribute("Width"), Is.Null, "ширину разделителя задаёт стиль");
                Assert.That(separator.Attribute("Height"), Is.Null, "высоту разделителя задаёт стиль");
                Assert.That(separator.Attribute("Foreground"), Is.Null, "цвет разделителя задаёт стиль палитры");
            });
        }
    }

    private static XDocument LoadMainView()
    {
        string path = Path.Combine(FindRepositoryRoot(), MainViewXaml);
        Assert.That(File.Exists(path), Is.True, $"не найден файл {MainViewXaml}");
        return XDocument.Load(path);
    }

    private static XElement FindByName(XDocument document, string name)
    {
        return document
            .Descendants()
            .FirstOrDefault(element => (string)element.Attribute(XName.Get("Name", Xaml.NamespaceName)) == name);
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
