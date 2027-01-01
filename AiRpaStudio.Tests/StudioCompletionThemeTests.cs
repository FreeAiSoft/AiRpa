using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

using RPA.Helpers;
using RPA.Shared.Models;

namespace AiRpaStudio.Tests;

/// <summary>
/// Оформление попапа IntelliSense (список подсказок и подсказка описания) в теме студии.
/// <para>
/// Дефект, который держат эти тесты: в тёмной теме список подсказок был <b>светлым с белыми буквами</b>.
/// Причина та же, что и у контекстных меню (см. <see cref="StudioMenuThemeTests"/>): попап живёт в
/// отдельном окне (<see cref="CompletionWindow"/> — наследник <see cref="Window"/>), поэтому проходы
/// темы по дереву студии до него не доходят. Своих кистей у него нет: <c>Window.Background</c> не задан
/// (клиент окна рисует система — белым), а <c>CompletionList.Background</c> прозрачный
/// (<c>TemplateBinding Background</c> без сеттера). Буквы при этом уже палитровые
/// (<c>SystemColors.WindowTextBrushKey</c>, который студия подменяет на <c>Foreground</c>) — отсюда
/// «светлая панель с белыми буквами».
/// </para>
/// <para>
/// Поэтому проверки не верят кистям «на слово», а открывают настоящее окно подсказок и смотрят на
/// материализованные части шаблона и на <b>фактический</b> фон под буквами. Тема студии подаётся теми же
/// словарями, что и в приложении (<see cref="StudioBrushes"/> + <see cref="StudioFonts"/>) — попап обязан
/// читать их ключи, а не знать про палитру: <c>Application.Current</c> тесты не создают намеренно
/// (см. <c>Design\DesignerTestHost.cs</c>).
/// </para>
/// </summary>
[Apartment(ApartmentState.STA)]
public class StudioCompletionThemeTests
{
    private const string CompletionFolder = @"AvalonEdit\ICSharpCode.AvalonEdit\CodeCompletion\";
    private const string CompletionListXaml = CompletionFolder + "CompletionList.xaml";
    private const string CompletionWindowCs = CompletionFolder + "CompletionWindow.cs";
    private const string CompletionWindowBaseCs = CompletionFolder + "CompletionWindowBase.cs";

    private const string MaterialDesignDefaults =
        "/MaterialDesignThemes.Wpf;component/Themes/MaterialDesign2.Defaults.xaml";

    // --- Поведение: живое окно подсказок.

    [Test]
    public void Popup_SurfaceComesFromPalette()
    {
        using PopupScope popup = OpenPopup(StudioPalette.Dark);

        Assert.Multiple(() =>
        {
            Assert.That(TryColorOf(popup.Window.Background), Is.EqualTo(StudioPalette.Dark.Surface),
                "окно подсказок осталось без фона: клиент окна рисует система (белым)");
            Assert.That(TryColorOf(popup.List.Background), Is.EqualTo(StudioPalette.Dark.Surface),
                "панель списка прозрачна (TemplateBinding Background без сеттера) — сквозь неё видно белое окно");
            Assert.That(TryColorOf(popup.ListBox.Background), Is.EqualTo(StudioPalette.Dark.Surface),
                "ListBox списка подсказок рисует фон системным шаблоном, а не палитрой");
        });
    }

    [Test]
    public void Popup_LightThemeSurfaceIsLight()
    {
        using PopupScope popup = OpenPopup(StudioPalette.Light);

        Assert.Multiple(() =>
        {
            Assert.That(TryColorOf(popup.Window.Background), Is.EqualTo(StudioPalette.Light.Surface),
                "светлая тема: окно подсказок обязано быть на палитре");
            Assert.That(TryColorOf(popup.List.Background), Is.EqualTo(StudioPalette.Light.Surface),
                "светлая тема: панель списка обязана быть на палитре");
        });
    }

    [Test]
    public void Popup_HasPaletteFrame()
    {
        using PopupScope popup = OpenPopup(StudioPalette.Dark);

        Assert.Multiple(() =>
        {
            Assert.That(popup.Window.BorderThickness.Left, Is.GreaterThan(0d),
                "у окна подсказок нет рамки: на тёмной поверхности он сливается с редактором");
            Assert.That(TryColorOf(popup.Window.BorderBrush), Is.EqualTo(StudioPalette.Dark.SeparatorStrong),
                "рамка окна подсказок не на палитре");
        });
    }

    [Test]
    public void Popup_ItemTextIsReadableOnActualBackdrop()
    {
        using PopupScope popup = OpenPopup(StudioPalette.Dark);

        List<TextBlock> texts = popup.ItemTexts();
        Assert.That(texts, Is.Not.Empty, "текст пунктов подсказки не отрисован");

        foreach (TextBlock text in texts)
        {
            Color? foreground = TryColorOf(text.Foreground);
            Color? backdrop = TryColorOf(BackdropOf(text));

            Assert.That(foreground, Is.EqualTo(StudioPalette.Dark.Foreground),
                $"буквы пункта «{text.Text}» не на палитре");
            Assert.That(backdrop, Is.EqualTo(StudioPalette.Dark.Surface),
                $"за буквами пункта «{text.Text}» не палитра (светлая плашка чужого окна/шаблона)");
            Assert.That(Contrast(foreground.Value, backdrop.Value), Is.GreaterThanOrEqualTo(4.5),
                $"буквы пункта «{text.Text}» не читаются на фактическом фоне");
        }
    }

    [Test]
    public void Popup_SelectedItemUsesPaletteSelection()
    {
        using PopupScope popup = OpenPopup(StudioPalette.Dark);

        popup.ListBox.SelectedIndex = 0;
        Pump(popup.Window);

        Border plate = popup.PlateOf(0);

        Assert.Multiple(() =>
        {
            Assert.That(TryColorOf(plate.Background), Is.EqualTo(StudioPalette.Dark.Selected),
                "подложка выбранного пункта не на палитре");
            Assert.That(TryColorOf(popup.ItemTexts().First().Foreground), Is.EqualTo(StudioPalette.Dark.Foreground),
                "текст выбранного пункта обязан остаться читаемым");
        });
    }

    [Test]
    public void Popup_UsesStudioPaletteNextToMaterialDesignStyles()
    {
        // Ровно окружение студии: App.xaml подключает MaterialDesign2.Defaults.xaml, и его неявные стили
        // имеют приоритет выше наследования. Попап обязан остаться на палитре студии.
        using PopupScope popup = OpenPopup(StudioPalette.Dark, withMaterialDesignStyles: true);

        Assert.Multiple(() =>
        {
            Assert.That(TryColorOf(popup.Window.Background), Is.EqualTo(StudioPalette.Dark.Surface),
                "окно подсказок осталось на поверхности MaterialDesign, а не студии");
            Assert.That(TryColorOf(popup.ListBox.Background), Is.EqualTo(StudioPalette.Dark.Surface),
                "фон списка подсказок перекрасил неявный стиль MaterialDesign");
            Assert.That(
                popup.ItemTexts().Select(text => TryColorOf(text.Foreground)).Distinct().ToList(),
                Is.EqualTo(new List<Color?> { StudioPalette.Dark.Foreground }),
                "буквы подсказки перекрасил неявный стиль MaterialDesign");
        });
    }

    [Test]
    public void Popup_FontIsStudioCodeFont()
    {
        using PopupScope popup = OpenPopup(StudioPalette.Dark);

        Assert.Multiple(() =>
        {
            Assert.That(popup.List.FontFamily?.Source, Is.EqualTo(StudioFonts.CodeFont.Source),
                "шрифт попапа не Studio.CodeFontFamily: подсказки выпадают из правила «Roboto везде»");
            Assert.That(popup.ListBox.FontFamily?.Source, Is.EqualTo(StudioFonts.CodeFont.Source),
                "шрифт списка попапа берётся не из ключа Studio.CodeFontFamily");
        });
    }

    [Test]
    public void Popup_FollowsThemeSwitch()
    {
        using PopupScope popup = OpenPopup(StudioPalette.Dark);

        Assert.That(TryColorOf(popup.Window.Background), Is.EqualTo(StudioPalette.Dark.Surface),
            "тёмная тема: окно подсказок обязано быть на палитре");

        // Смена темы студии: те же вызовы, что делает AppSettings.ApplyTheme.
        StudioBrushes.ApplyPalette(popup.Resources, StudioPalette.Light);
        Pump(popup.Window);

        Assert.Multiple(() =>
        {
            Assert.That(TryColorOf(popup.Window.Background), Is.EqualTo(StudioPalette.Light.Surface),
                "после смены темы окно подсказок не перекрасилось: цвет закеширован, а не взят по ключу");
            Assert.That(TryColorOf(popup.List.Background), Is.EqualTo(StudioPalette.Light.Surface),
                "после смены темы панель списка не перекрасилась");
            Assert.That(
                popup.ItemTexts().Select(text => TryColorOf(text.Foreground)).Distinct().ToList(),
                Is.EqualTo(new List<Color?> { StudioPalette.Light.Foreground }),
                "после смены темы буквы подсказки остались от прежней темы");
        });
    }

    [Test]
    public void Popup_RoslynEditorCompletionBackgroundIsPaletteSurface()
    {
        // RoslynPad после создания окна подсказок присваивает ему CompletionBackground
        // (по умолчанию светло-серый) — локальное значение перекрывает ключ темы из
        // CompletionWindowBase, и вокруг списка в тёмной теме остаётся светлая рамка 7 px.
        var editor = new RoslynPad.Editor.CodeTextEditor();

        StudioEditorTheme.ApplyCompletionBackground(editor, StudioTheme.Dark);

        Assert.That(TryColorOf(editor.CompletionBackground), Is.EqualTo(StudioPalette.Dark.Surface),
            "фон попапа подсказок Roslyn-редактора остался дефолтным — вокруг списка светлая рамка");

        StudioEditorTheme.ApplyCompletionBackground(editor, StudioTheme.Light);

        Assert.That(TryColorOf(editor.CompletionBackground), Is.EqualTo(StudioPalette.Light.Surface),
            "светлая тема: фон попапа обязан быть на палитре");
    }

    [Test]
    public void Popup_RoslynOverwriteOfWindowBackgroundKeepsPalette()
    {
        var editor = new RoslynPad.Editor.CodeTextEditor();
        StudioEditorTheme.ApplyCompletionBackground(editor, StudioTheme.Dark);

        var window = new CompletionWindow(editor.TextArea);

        // Ровно то, что делает RoslynPad (CodeTextEditor.InitializeCompletionWindow).
        window.Background = editor.CompletionBackground;

        Assert.That(TryColorOf(window.Background), Is.EqualTo(StudioPalette.Dark.Surface),
            "окно подсказок Roslyn-редактора осталось светлым");
    }

    [Test]
    public void Sources_RoslynExpressionEditorSetsCompletionBackground()
    {
        string source = ReadSource(@"AiRpaStudio\CSharpExpressionEditor\RoslynExpressionEditorInstance2.cs");

        Assert.That(source, Does.Contain("ApplyCompletionBackground"),
            "редактор выражений обязан ставить фон попапа подсказок из палитры: иначе RoslynPad вернёт светлый");
    }
    // --- Стражи по исходникам форка AvalonEdit: без зашитых цветов, только ключи темы.

    [Test]
    public void Sources_CompletionListXamlUsesThemeKeysOnly()
    {
        string xaml = ReadSource(CompletionListXaml);

        Assert.Multiple(() =>
        {
            Assert.That(Regex.IsMatch(xaml, "#[0-9A-Fa-f]{6}"), Is.False,
                "в шаблоне списка подсказок зашиты цвета — они обязаны приходить из ключей темы");
            Assert.That(xaml, Does.Contain("SystemColors.WindowBrushKey"),
                "фон списка подсказок обязан читать ключ темы (студия подменяет его на Surface)");
            Assert.That(xaml, Does.Contain("SystemColors.WindowTextBrushKey"),
                "текст списка подсказок обязан читать ключ темы (студия подменяет его на Foreground)");
            Assert.That(xaml, Does.Contain(StudioFonts.CodeFontFamilyKey),
                "шрифт списка подсказок обязан читать ключ Studio.CodeFontFamily");
        });
    }

    [Test]
    public void Sources_CompletionWindowTakesSurfaceFromThemeKeys()
    {
        string windowBase = ReadSource(CompletionWindowBaseCs);
        string window = ReadSource(CompletionWindowCs);

        Assert.Multiple(() =>
        {
            Assert.That(
                Regex.IsMatch(windowBase, @"SetResourceReference\s*\(\s*BackgroundProperty\s*,\s*SystemColors\.WindowBrushKey\s*\)"),
                Is.True,
                "окно подсказок обязано брать Background по ключу SystemColors.WindowBrushKey — иначе клиент окна белый");
            Assert.That(
                Regex.IsMatch(windowBase, @"SetResourceReference\s*\(\s*BorderBrushProperty\s*,\s*SystemColors\.ActiveBorderBrushKey\s*\)"),
                Is.True,
                "рамка окна подсказок обязана брать цвет из ключа ActiveBorderBrushKey (студия держит на SeparatorStrong)");
            Assert.That(windowBase, Does.Not.Contain("#FF"),
                "в коде окна подсказок не должно быть зашитых цветов");
            Assert.That(window, Does.Contain("SystemColors.InfoBrushKey"),
                "подсказка описания символа (ToolTip) обязана читать ключ InfoBrushKey — студия держит его на SurfaceAlt");
            Assert.That(window, Does.Contain("SystemColors.InfoTextBrushKey"),
                "текст подсказки описания обязан читать ключ InfoTextBrushKey");
        });
    }

    [Test]
    public void Document_RecordsCompletionPopupInvariant()
    {
        string document = ReadSource(@"AiRpaStudio\AGENTS.md");

        Assert.Multiple(() =>
        {
            Assert.That(document, Does.Contain("CompletionWindow"),
                "правила студии обязаны называть причину: попап подсказок — отдельное окно, проходы темы до него не доходят");
            Assert.That(document, Does.Contain("StudioCompletionThemeTests"),
                "документ обязан ссылаться на стражи попапа подсказок");
        });
    }

    // --- Инфраструктура: живое окно подсказок и части его шаблона.

    /// <summary>Открытое окно подсказок с ресурсами темы студии; закрывается в <see cref="Dispose"/>.</summary>
    private sealed class PopupScope : IDisposable
    {
        public CompletionWindow Window { get; set; }

        public CompletionList List { get; set; }

        public CompletionListBox ListBox { get; set; }

        public ResourceDictionary Resources { get; set; }

        public List<TextBlock> ItemTexts()
        {
            return VisualWalk(ListBox).OfType<TextBlock>().Where(text => !string.IsNullOrEmpty(text.Text)).ToList();
        }

        public Border PlateOf(int index)
        {
            ListBoxItem container = ListBox.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem;
            Assert.That(container, Is.Not.Null, "пункт списка подсказок не материализован");

            Border plate = VisualChildren(container).OfType<Border>().FirstOrDefault();
            Assert.That(plate, Is.Not.Null, "у пункта нет подложки: шаблон пункта чужой");
            return plate;
        }

        public void Dispose()
        {
            Window?.Close();
        }
    }

    private static PopupScope OpenPopup(StudioThemeColors palette, bool withMaterialDesignStyles = false)
    {
        var resources = new ResourceDictionary();

        if (withMaterialDesignStyles)
        {
            resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(MaterialDesignDefaults, UriKind.Relative)
            });
        }

        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        var editor = new TextEditor { Text = "Console." };
        var window = new CompletionWindow(editor.TextArea) { Width = 260 };
        window.Resources = resources;

        foreach (string name in new[] { "Console", "Contains", "Clear" })
        {
            window.CompletionList.CompletionData.Add(new TestCompletionData(name));
        }

        window.Show();
        Pump(window);

        return new PopupScope
        {
            Window = window,
            List = window.CompletionList,
            ListBox = window.CompletionList.ListBox,
            Resources = resources
        };
    }

    private sealed class TestCompletionData : ICompletionData
    {
        public TestCompletionData(string text)
        {
            Text = text;
        }

        public ImageSource Image => null;

        public string Text { get; }

        public object Content => Text;

        public object Description => null;

        public double Priority => 0;

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
        }
    }

    /// <summary>Протягивает очередь диспетчера до отложенных проходов раскладки.</summary>
    private static void Pump(Window window)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }

    /// <summary>
    /// Первая непрозрачная кисть фона под элементом — то, что реально видно за буквами.
    /// Так ловится белый клиент окна, даже если сам список объявил прозрачный фон.
    /// </summary>
    private static Brush BackdropOf(DependencyObject element)
    {
        for (DependencyObject current = element; current != null; current = ParentOf(current))
        {
            Brush background = BackgroundOf(current);
            if (background is SolidColorBrush solid && solid.Color.A != 0)
            {
                return background;
            }
        }

        return Brushes.Transparent;
    }

    private static Brush BackgroundOf(DependencyObject element)
    {
        if (element is Control control)
        {
            return control.Background;
        }

        if (element is Panel panel)
        {
            return panel.Background;
        }

        return element is Border border ? border.Background : null;
    }

    private static DependencyObject ParentOf(DependencyObject element)
    {
        if (element == null)
        {
            return null;
        }

        DependencyObject parent = LogicalTreeHelper.GetParent(element);
        if (parent == null && element is Visual)
        {
            parent = VisualTreeHelper.GetParent(element);
        }

        return parent;
    }

    private static IEnumerable<DependencyObject> VisualChildren(DependencyObject root)
    {
        int count = root is Visual ? VisualTreeHelper.GetChildrenCount(root) : 0;
        for (int index = 0; index < count; index++)
        {
            yield return VisualTreeHelper.GetChild(root, index);
        }
    }

    private static IEnumerable<DependencyObject> VisualWalk(DependencyObject root)
    {
        foreach (DependencyObject child in VisualChildren(root))
        {
            yield return child;

            foreach (DependencyObject descendant in VisualWalk(child))
            {
                yield return descendant;
            }
        }
    }

    private static Color? TryColorOf(Brush brush)
    {
        return brush is SolidColorBrush solid ? solid.Color : (Color?)null;
    }

    /// <summary>Отношение контраста WCAG: 1 — неразличимо, 21 — чёрное на белом.</summary>
    private static double Contrast(Color first, Color second)
    {
        double a = RelativeLuminance(first);
        double b = RelativeLuminance(second);

        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double RelativeLuminance(Color color)
    {
        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    private static double Channel(byte value)
    {
        double channel = value / 255d;
        return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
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
