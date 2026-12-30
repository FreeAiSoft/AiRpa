using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using NUnit.Framework;

using RPA.Helpers;

namespace AiRpaStudio.Tests;

/// <summary>
/// Тема кнопок дизайнера активности «Запуск активности» (<c>Activities.Flow\Designers\RunScriptDesigner.xaml</c>).
/// <para>
/// Регресс: в тёмной теме кнопки «Изменить аргументы» и «Импорт аргументов» были светлыми, а буквы на них —
/// светлыми, то есть подписи не читались. Причина: кнопки внутри активностей не темизирует никто —
/// <see cref="WfActivityTheme"/> в рабочем режиме (кэш словаря WF, <c>WfColorResourcesOverride.IsInstalled</c>)
/// выходит до пост-покраски, а <c>WfVisualTreeThemer</c> знает только <c>TreeView</c>/<c>TextBox</c>/
/// <c>ScrollBar</c>/<c>ComboBox</c>. Пустая заглушка <c>WfActivityTheme.UseNativeControlStyles</c> снимает
/// только MaterialDesign, поэтому кнопка возвращается к шаблону Aero2: плашка <c>ButtonNormalBackground</c>
/// (светлая, и <c>StudioBrushes</c> её не переопределяет — это не ключ <c>SystemColors</c>), а <c>Foreground</c>
/// кнопка наследует от <c>SystemColors.ControlTextBrushKey</c>, которому студия отдаёт <c>Studio.Foreground</c>
/// (в тёмной теме белый).
/// </para>
/// <para>
/// Лечение точечное: в ресурсах дизайнера объявлен собственный стиль кнопки с палитровыми кистями
/// (<c>Studio.*</c> через <c>DynamicResource</c>) и собственным <c>ControlTemplate</c>, чтобы шаблон Aero2
/// не участвовал вовсе. Тесты держат три вещи: стиль подключён к обеим кнопкам явно, в стиле нет зашитых
/// цветов (только ключи палитры) и кисти реально следуют за сменой темы.
/// </para>
/// </summary>
[Apartment(ApartmentState.STA)]
public class RunScriptDesignerThemeTests
{
    private const string StyleKey = "RunScript.ActionButtonStyle";

    private static readonly string[] PaletteKeys =
    {
        StudioBrushes.SurfaceAltKey,
        StudioBrushes.ForegroundKey,
        StudioBrushes.SeparatorStrongKey,
        StudioBrushes.HoverKey,
        StudioBrushes.SelectedKey
    };

    // --- Стиль объявлен и подключён. ---

    [Test]
    public void Buttons_UseThemedStyleExplicitly()
    {
        string xaml = ReadDesigner();

        foreach (string resource in new[] { "ActivitiesFlow.change_args", "ActivitiesFlow.import_args" })
        {
            Match button = Regex.Match(
                xaml,
                "<Button[^>]*Content=\"\\{x:Static local:" + Regex.Escape(resource) + "\\}\"[^>]*>",
                RegexOptions.Singleline);

            Assert.That(button.Success, Is.True, "в дизайнере не найдена кнопка " + resource);
            Assert.That(button.Value, Does.Contain("Style=\"{StaticResource " + StyleKey + "}\""),
                resource + ": стиль обязан быть задан ЯВНО — неявную заглушку и MaterialDesign из App.xaml "
                + "перебивает только явный стиль, иначе кнопка снова уйдёт на шаблон Aero2");
        }
    }

    [Test]
    public void Style_IsDeclaredInDesignerResources()
    {
        string xaml = ReadDesigner();

        int resourcesStart = xaml.IndexOf("<sap:ActivityDesigner.Resources>", StringComparison.Ordinal);
        int resourcesEnd = xaml.IndexOf("</sap:ActivityDesigner.Resources>", StringComparison.Ordinal);
        int styleStart = xaml.IndexOf("<Style x:Key=\"" + StyleKey + "\"", StringComparison.Ordinal);

        Assert.Multiple(() =>
        {
            Assert.That(resourcesStart, Is.GreaterThanOrEqualTo(0), "нет словаря ресурсов дизайнера");
            Assert.That(styleStart, Is.GreaterThan(resourcesStart),
                "стиль должен быть объявлен в sap:ActivityDesigner.Resources — иначе он не виден кнопкам");
            Assert.That(styleStart, Is.LessThan(resourcesEnd),
                "стиль объявлен вне словаря ресурсов дизайнера");
        });
    }

    // --- В стиле нет зашитых цветов: только ключи палитры. ---

    [Test]
    public void Style_HasNoHardcodedColours()
    {
        string style = StyleBlock();

        Assert.Multiple(() =>
        {
            Assert.That(Regex.IsMatch(style, "#[0-9A-Fa-f]{6,8}"), Is.False,
                "в стиле остался зашитый цвет: он не изменится при смене темы");
            Assert.That(Regex.IsMatch(style, @"\bBrushes\.(Black|White|Gray|LightGray|WhiteSmoke)\b"), Is.False,
                "системная кисть в стиле не читается в одной из тем");
            Assert.That(Regex.IsMatch(style, "Value=\"(White|Black|LightGray|Gray|Transparent)\""), Is.False,
                "литеральный цвет в стиле не из палитры");
        });
    }

    [Test]
    public void Style_UsesOnlyPaletteKeys()
    {
        string style = StyleBlock();

        List<string> referenced = Regex.Matches(style, "\\{DynamicResource ([A-Za-z.]+)\\}")
            .Cast<Match>()
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.That(referenced, Is.EquivalentTo(PaletteKeys),
            "кнопка обязана брать цвета палитры студии: плита SurfaceAlt, текст Foreground, рамка "
            + "SeparatorStrong, состояния Hover/Selected");

        foreach (string key in referenced)
        {
            Assert.That(StudioBrushes.AliasKeys, Does.Contain(key),
                "ключа " + key + " нет среди алиасов StudioBrushes — DynamicResource не разрешится");
        }

        Assert.That(style, Does.Not.Contain("{StaticResource"),
            "StaticResource запёк бы цвет первой темы: при переключении темы кнопка осталась бы прежней");
    }

    // --- Свой шаблон и состояния: шаблон Aero2 не участвует. ---

    [Test]
    public void Style_OwnsTemplateWithHoverPressedAndDisabledStates()
    {
        string style = StyleBlock();

        Assert.Multiple(() =>
        {
            Assert.That(style, Does.Contain("<ControlTemplate TargetType=\"Button\">"),
                "без собственного шаблона светлую плашку рисует шаблон Aero2 (ButtonChrome)");
            Assert.That(style, Does.Contain("<ContentPresenter"),
                "подпись кнопки должна оставаться текстом (Content), а не иконкой");
            Assert.That(style, Does.Contain("Property=\"IsMouseOver\""), "нет состояния наведения");
            Assert.That(style, Does.Contain("Property=\"IsPressed\""), "нет состояния нажатия");
            Assert.That(style, Does.Contain("Property=\"IsEnabled\""),
                "выключенная активность (чекбокс в ActivityTop) гасит кнопки — состояние нужно");
            Assert.That(style, Does.Contain("x:Name=\"ButtonBorder\""),
                "плашка рисуется именованным Border: триггеры шаблона целятся в него");
        });
    }

    // --- Кисти следуют за сменой темы (DynamicResource, а не запечённый цвет). ---

    [Test]
    public void Style_BrushesFollowThemeSwitch()
    {
        var root = new Grid();
        StudioBrushes.ApplyPalette(root.Resources, StudioPalette.Dark);

        Button button = CreateButton(root, "Изменить аргументы");
        Pump(root);

        Assert.Multiple(() =>
        {
            Assert.That(ColorOf(button.Background), Is.EqualTo(StudioPalette.Dark.SurfaceAlt),
                "плита кнопки — приподнятая поверхность палитры, а не светлая плашка Aero2");
            Assert.That(ColorOf(button.Foreground), Is.EqualTo(StudioPalette.Dark.Foreground),
                "буквы кнопки в тёмной теме обязаны читаться");
            Assert.That(ColorOf(button.BorderBrush), Is.EqualTo(StudioPalette.Dark.SeparatorStrong));
        });

        // Смена темы: StudioBrushes переписывает словарь (Remove + Add), DynamicResource обязан отозваться.
        StudioBrushes.ApplyPalette(root.Resources, StudioPalette.Light);
        Pump(root);

        Assert.Multiple(() =>
        {
            Assert.That(ColorOf(button.Background), Is.EqualTo(StudioPalette.Light.SurfaceAlt),
                "после переключения на светлую тему кнопка осталась тёмной");
            Assert.That(ColorOf(button.Foreground), Is.EqualTo(StudioPalette.Light.Foreground),
                "буквы кнопки остались от прежней палитры");
        });
    }

    [Test]
    public void Style_PaintsPlateFromPaletteThroughOwnTemplate()
    {
        // Шаблон собственный: плашку рисует наш Border с палитровой кистью, а не хром Aero2.
        var root = new Grid();
        StudioBrushes.ApplyPalette(root.Resources, StudioPalette.Dark);

        Button button = CreateButton(root, "Импорт аргументов");
        Pump(root);

        Border border = Visuals(button).OfType<Border>().FirstOrDefault();

        Assert.Multiple(() =>
        {
            Assert.That(button.Template, Is.Not.Null, "у кнопки нет собственного шаблона: плашку рисует Aero2");
            Assert.That(border, Is.Not.Null, "в шаблоне кнопки нет Border — плашку рисует чужой шаблон");
            Assert.That(ColorOf(border.Background), Is.EqualTo(StudioPalette.Dark.SurfaceAlt),
                "плашка шаблона обязана быть плитой палитры");
        });
    }

    // --- Рендер: плашка тёмная, подпись светлее плиты (регресс «светлая кнопка со светлыми буквами»). ---

    [Test]
    public void RenderedButton_DarkTheme_HasDarkPlateAndReadableCaption()
    {
        var root = new Grid { Background = new SolidColorBrush(StudioPalette.Dark.Surface) };

        StudioBrushes.ApplyPalette(root.Resources, StudioPalette.Dark);

        Button button = CreateButton(root, "Изменить аргументы");
        button.Width = 160;
        button.Height = 26;
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.VerticalAlignment = VerticalAlignment.Top;
        button.Margin = new Thickness(20, 20, 0, 0);

        // Корень растянут на клиентскую область окна: его система координат совпадает с началом битмапа
        // (RenderTargetBitmap учитывает смещение визуала относительно родителя).
        var window = new Window
        {
            Width = 320,
            Height = 160,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            Content = root
        };

        window.Show();
        try
        {
            PumpWindow(window);

            int width = (int)Math.Ceiling(root.ActualWidth);
            int height = (int)Math.Ceiling(root.ActualHeight);
            Assert.That(width, Is.GreaterThan(100), "кнопка не развернулась — проверять нечего");

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);

            int stride = width * 4;
            var pixels = new byte[stride * height];
            bitmap.CopyPixels(pixels, stride, 0);

            Point origin = button.TranslatePoint(new Point(0, 0), root);

            // Внутри рамки: самый частый цвет — плита кнопки, а светлее плиты должны быть только буквы.
            double plateLuminance = StudioPalette.Luminance(StudioPalette.Dark.SurfaceAlt);
            var histogram = new Dictionary<int, int>();
            int light = 0;
            int total = 0;

            for (int y = (int)Math.Ceiling(origin.Y) + 1; y <= (int)Math.Floor(origin.Y + button.ActualHeight) - 1; y++)
            {
                for (int x = (int)Math.Ceiling(origin.X) + 1; x <= (int)Math.Floor(origin.X + button.ActualWidth) - 1; x++)
                {
                    int index = (y * stride) + (x * 4);
                    if (pixels[index + 3] == 0)
                    {
                        continue;
                    }

                    int key = (pixels[index + 2] << 16) | (pixels[index + 1] << 8) | pixels[index];
                    histogram.TryGetValue(key, out int count);
                    histogram[key] = count + 1;
                    total++;

                    Color colour = Color.FromRgb(pixels[index + 2], pixels[index + 1], pixels[index]);
                    if (StudioPalette.Luminance(colour) > plateLuminance + WfThemeStyles.LightPlateThreshold)
                    {
                        light++;
                    }
                }
            }

            Assert.That(total, Is.GreaterThan(1000), "кнопка не отрисовалась");

            int modeKey = histogram.OrderByDescending(pair => pair.Value).Select(pair => pair.Key).First();
            var plate = Color.FromRgb((byte)(modeKey >> 16), (byte)(modeKey >> 8), (byte)modeKey);

            Assert.Multiple(() =>
            {
                Assert.That(StudioPalette.Luminance(plate), Is.EqualTo(plateLuminance).Within(0.02),
                    "плита кнопки не цвета палитры (SurfaceAlt): светлая плашка шаблона Aero2 осталась");
                Assert.That(light, Is.GreaterThan(0),
                    "на кнопке не видно подписи: буквы не светлее плиты, то есть сливаются с ней");
                Assert.That((double)light / total, Is.LessThan(0.5),
                    "светлые пиксели занимают полкнопки: буквы на светлой плашке");
            });
        }
        finally
        {
            window.Close();
        }
    }

    // --- Вспомогательное. ---

    private static Button CreateButton(Grid root, string content)
    {
        var button = new Button { Content = content, Style = (Style)LoadStyle()[StyleKey] };
        root.Children.Add(button);

        return button;
    }

    private static string ReadDesigner()
    {
        string path = Path.Combine(FindRepositoryRoot(), "Activities.Flow", "Designers", "RunScriptDesigner.xaml");

        Assert.That(File.Exists(path), Is.True, "не найден дизайнер: " + path);

        return File.ReadAllText(path);
    }

    /// <summary>Объявление стиля кнопки из дизайнера (без комментария перед ним: он объясняет причину дефекта).</summary>
    private static string StyleBlock()
    {
        string xaml = ReadDesigner();

        Match block = Regex.Match(
            xaml,
            "<Style x:Key=\"" + Regex.Escape(StyleKey) + "\".*?</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.That(block.Success, Is.True, "не найден стиль " + StyleKey);

        return block.Value;
    }

    /// <summary>
    /// Загружает объявление стиля из дизайнера как настоящий <see cref="ResourceDictionary"/>: так тесты
    /// проверяют реальные значения сеттеров и шаблон, а не только текст XAML.
    /// </summary>
    private static ResourceDictionary LoadStyle()
    {
        string xaml =
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\""
            + " xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">"
            + StyleBlock()
            + "</ResourceDictionary>";

        return (ResourceDictionary)XamlReader.Parse(xaml);
    }

    private static void Pump(FrameworkElement root)
    {
        root.Measure(new Size(400, 200));
        root.Arrange(new Rect(0, 0, 400, 200));
        root.UpdateLayout();
    }

    /// <summary>Прогон диспетчера для окна: раскладка, применение шаблонов и отрисовка до кадра.</summary>
    private static void PumpWindow(Window window)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }


    private static Color? ColorOf(Brush brush)
    {
        return brush is SolidColorBrush solid ? solid.Color : (Color?)null;
    }

    /// <summary>Обход визуального дерева: части шаблона (Border плашки) в логическом дереве кнопки не видны.</summary>
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int index = 0; index < count; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            yield return child;

            foreach (DependencyObject descendant in Visuals(child))
            {
                yield return descendant;
            }
        }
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
