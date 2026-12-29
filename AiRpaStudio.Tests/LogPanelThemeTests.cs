using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using NUnit.Framework;

using RPA.Helpers;

using RPA.Shared.Models;

namespace AiRpaStudio.Tests;

/// <summary>
/// Стражи панели «Log» (<c>LogControlLibrary\Controls\LogViewerControl.xaml</c>).
/// <para>
/// Приёмка по макету (макет2.jpg) показала «местами не тот фон»: полоса справа от колонки
/// «Сообщение» (ширина колонки «Уровень» в XAML разошлась с конвертером), плита под последней
/// строкой (у ListView не было своей поверхности), popup комбобокса и поле поиска (работали
/// НЕЯВНЫЕ стили MaterialDesign из App.xaml — их шаблоны красят фон кистями MaterialDesign).
/// </para>
/// <para>
/// Панель живёт в сторонней сборке и не ссылается на RPA.Helpers, поэтому цвета приходят в неё
/// строковыми ключами <c>Studio.*</c>. Здесь сторожятся и исходники, и живая раскладка: контрол
/// хостится в окне с палитрой студии, после чего проверяются фактические кисти и пиксели кадра.
/// </para>
/// </summary>
[Apartment(ApartmentState.STA)]
public class LogPanelThemeTests
{
    private const string XamlRelative = @"LogControlLibrary\Controls\LogViewerControl.xaml";
    private const string ConverterRelative = @"LogControlLibrary\Converters\MessageColumnWidthConverter.cs";
    private const string ScrollBarRelative = @"AiRpaStudio\Themes\StudioScrollBar.xaml";

    // --- Стражи по исходникам ---

    [Test]
    public void Xaml_HasPanelPlateOnRootGridAndListView()
    {
        string xaml = Read(XamlRelative);

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Contain("<Grid Background=\"{DynamicResource Studio.Surface}\">"),
                "корневая сетка панели обязана красить свою плиту: иначе в зазорах просвечивает подложка док-панели");
            Assert.That(xaml, Does.Contain("x:Key=\"LogListViewStyle\" TargetType=\"ListView\""),
                "у списка логов обязан быть свой стиль (неявный стиль MaterialDesign плиту не рисует)");
            Assert.That(xaml, Does.Contain("Style=\"{StaticResource LogListViewStyle}\""),
                "ListView не использует LogListViewStyle");
            Assert.That(xaml, Does.Contain("<Setter Property=\"Background\" Value=\"{DynamicResource Studio.Surface}\"/>"),
                "плита списка логов — Studio.Surface");
        });
    }

    [Test]
    public void Xaml_ListViewShowsHeaderOutsideScrollViewer()
    {
        string xaml = Read(XamlRelative);
        int style = xaml.IndexOf("x:Key=\"LogListViewStyle\"", StringComparison.Ordinal);

        Assert.That(style, Is.GreaterThan(0), "не найден LogListViewStyle");

        string body = xaml.Substring(style);

        Assert.Multiple(() =>
        {
            Assert.That(body, Does.Contain("<GridViewHeaderRowPresenter"),
                "шапка колонок рисуется шаблоном списка");
            Assert.That(body, Does.Contain("Path=View.Columns"),
                "шапка обязана брать колонки у GridView (иначе заголовков не будет вовсе)");
            Assert.That(body, Does.Contain("x:Name=\"PART_ScrollViewer\""),
                "содержимое списка — в ScrollViewer");
            Assert.That(body, Does.Contain("HorizontalScrollBarVisibility=\"Disabled\""),
                "горизонтальной прокрутки у списка логов быть не должно");
        });
    }

    [Test]
    public void Xaml_ControlsUseExplicitStylesInsteadOfImplicitMaterialDesign()
    {
        string xaml = Read(XamlRelative);

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Contain("Style=\"{StaticResource LogComboBoxStyle}\""),
                "фильтр по виду лога обязан задавать Style явно: неявный стиль MaterialDesign рисует popup " +
                "и пункты списка своей палитрой");
            Assert.That(xaml, Does.Contain("Style=\"{StaticResource LogInputTextBoxStyle}\""),
                "поле поиска обязано задавать Style явно (иначе подчёркивание и рамки MaterialDesign)");
            Assert.That(xaml, Does.Contain("Style=\"{StaticResource LogCellTextBoxStyle}\""),
                "ячейки строк обязаны задавать Style явно");
            Assert.That(xaml, Does.Contain("BasedOn=\"{StaticResource LogCellTextBoxStyle}\""),
                "стиль колонки «Уровень» наследует chrome-less ячейку");
            Assert.That(xaml, Does.Contain("x:Key=\"LogCheckBoxStyle\" TargetType=\"CheckBox\""),
                "флажок «Автопрокрутка» — свой стиль");
        });
    }

    [Test]
    public void Xaml_ComboPopupIsStudioSurfaceWithHairline()
    {
        string xaml = Read(XamlRelative);
        int style = xaml.IndexOf("x:Key=\"LogComboBoxStyle\"", StringComparison.Ordinal);
        int end = xaml.IndexOf("x:Key=\"LogInputTextBoxStyle\"", StringComparison.Ordinal);

        Assert.That(style, Is.GreaterThan(0));
        Assert.That(end, Is.GreaterThan(style));

        string combo = xaml.Substring(style, end - style);

        Assert.Multiple(() =>
        {
            Assert.That(combo, Does.Contain("x:Name=\"PART_Popup\""), "popup комбобокса — свой шаблон");
            Assert.That(combo, Does.Contain("Background=\"{DynamicResource Studio.Surface}\""),
                "плита выпадающего списка — Studio.Surface");
            Assert.That(combo, Does.Contain("BorderBrush=\"{DynamicResource Studio.SeparatorStrong}\""),
                "рамка выпадающего списка — hairline палитры");
            Assert.That(combo, Does.Not.Contain("DropShadowEffect"), "popup — hairline, без тени");
            Assert.That(combo, Does.Contain("MinWidth=\"{TemplateBinding ActualWidth}\""),
                "список не уже самого поля");
        });
    }

    [Test]
    public void Xaml_InnerToggleButtonsHaveExplicitStyle()
    {
        string xaml = Read(XamlRelative);

        Assert.That(xaml, Does.Contain("Style=\"{StaticResource LogStretchedToggleButtonStyle}\""),
            "внутренний ToggleButton шаблона обязан задавать стиль явно: неявный стиль MaterialDesign — " +
            "переключатель с Width = 34, он распирает коробку комбобокса");
    }

    [Test]
    public void Xaml_UsesOnlyStudioPalette_NoMaterialDesignBrushes()
    {
        string xaml = Read(XamlRelative);

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Not.Contain("MaterialDesign.Brush."),
                "палитра MaterialDesign не источник цветов студии");
            Assert.That(xaml, Does.Not.Contain("MaterialDesignTheme"), "шаблоны MaterialDesign в панели не используются");
        });
    }

    [Test]
    public void MessageColumnWidth_MatchesColumnsAndScrollBar()
    {
        string converter = Read(ConverterRelative);
        string xaml = Read(XamlRelative);
        string scrollBar = Read(ScrollBarRelative);

        double time = Constant(converter, "TimeColumnWidth");
        double level = Constant(converter, "LevelColumnWidth");
        double scroll = Constant(converter, "ScrollbarMargin");

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Contain($"<GridViewColumn Width=\"{time:0}\">"),
                "ширина колонки «Время» в XAML разошлась с конвертером — колонки перестанут доходить до скролла");
            Assert.That(xaml, Does.Contain($"<GridViewColumn Width=\"{level:0}\">"),
                "ширина колонки «Уровень» в XAML разошлась с конвертером (это и давало полосу справа)");
            Assert.That(scrollBar, Does.Contain($"<Setter Property=\"Width\" Value=\"{scroll:0}\" />"),
                "плоский скролл студии другой ширины — колонка «Сообщение» снова не дойдёт до скролла");
        });
    }

    [Test]
    public void SourceConvertersKeepTranslucentRowOverlay()
    {
        string background = Read(@"LogControlLibrary\Converters\LogLevelToBackgroundConverter.cs");

        Assert.That(background, Does.Contain("0x18"),
            "фон строки — полупрозрачная накладка на плиту панели, а не сплошной цвет");
    }

    [Test]
    public void FatalFilterIcon_IsMockupPurple()
    {
        // макет2.jpg, строка фильтров панели «Log»: глиф Fatal (череп) — фиолетовый,
        // среднее по ядру глифа #A74ABC (снято попиксельно). Раньше он был вторым красным
        // и на глаз не отличался от Error.
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, StudioPalette.For(StudioTheme.Dark));

        Color fatal = ((SolidColorBrush)resources[StudioBrushes.SemanticLogFatalKey]).Color;
        Color error = ((SolidColorBrush)resources[StudioBrushes.SemanticLogErrorKey]).Color;

        Assert.Multiple(() =>
        {
            Assert.That(fatal, Is.EqualTo(Color.FromRgb(0xA7, 0x4A, 0xBC)),
                "заливка иконки Fatal — фиолетовый макет2 (#A74ABC)");
            Assert.That(fatal.A, Is.EqualTo(255), "глиф непрозрачный — читается на любой поверхности панели");
            Assert.That(fatal, Is.Not.EqualTo(error), "Fatal и Error обязаны различаться цветом");
        });
    }

    [Test]
    public void FatalIconInPanel_IsFilledWithSemanticBrush()
    {
        string xaml = Read(XamlRelative);
        int skull = xaml.IndexOf("Kind=\"Skull\"", StringComparison.Ordinal);

        Assert.That(skull, Is.GreaterThan(0), "не найдена иконка Fatal (Kind=\"Skull\")");

        string icon = xaml.Substring(skull, Math.Min(400, xaml.Length - skull));

        Assert.That(icon, Does.Contain("{DynamicResource Studio.Semantic.Log.Fatal}"),
            "иконка Fatal обязана брать заливку из семантики Studio.Semantic.Log.Fatal");
    }

    // --- Живая раскладка: контрол хостится в окне с палитрой студии ---

    [Test]
    public void Hosted_PanelPlateHeaderAndRowsUseStudioPalette()
    {
        StudioThemeColors palette = StudioPalette.For(StudioTheme.Dark);
        LogControlLibrary.Controls.LogViewerControl control = HostInWindow(palette, out Window window);

        try
        {
            AddLogs(control);

            var listView = control.FindName("LogListView") as ListView;
            Assert.That(listView, Is.Not.Null, "не найден список логов");

            var headers = Descendants<GridViewColumnHeader>(listView).ToList();
            var scrollViewer = Descendants<ScrollViewer>(listView).FirstOrDefault();
            var rows = Descendants<ListViewItem>(listView).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(ColorOf(listView.Background), Is.EqualTo(palette.Surface),
                    "плита списка логов — Studio.Surface");
                Assert.That(scrollViewer, Is.Not.Null, "в шаблоне списка нет ScrollViewer");
                Assert.That(ColorOf(scrollViewer.Background), Is.EqualTo(palette.Surface),
                    "жёлоб скролла не должен показывать чужой фон");
                Assert.That(headers.Count, Is.GreaterThanOrEqualTo(3),
                    "шапка колонок не построилась: GridViewHeaderRowPresenter не получил колонки GridView");
                Assert.That(headers.All(h => ColorOf(h.Background) == palette.Surface), Is.True,
                    "шапка колонок — на той же плите Studio.Surface");
                Assert.That(rows, Is.Not.Empty, "строки логов не построились");
                Assert.That(rows.All(r => AlphaOf(r.Background) == 0x18), Is.True,
                    "фон строки — полупрозрачная накладка уровня поверх плиты панели");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Hosted_SearchFieldAndComboPopupUseStudioPalette()
    {
        StudioThemeColors palette = StudioPalette.For(StudioTheme.Dark);
        LogControlLibrary.Controls.LogViewerControl control = HostInWindow(palette, out Window window);

        try
        {
            var search = Descendants<TextBox>(control)
                .FirstOrDefault(tb => BindingPath(tb, TextBox.TextProperty) == "SearchText");
            var combo = Descendants<ComboBox>(control).FirstOrDefault();

            Assert.That(search, Is.Not.Null, "не найдено поле поиска");
            Assert.That(combo, Is.Not.Null, "не найден фильтр по виду лога");

            combo.ApplyTemplate();
            combo.IsDropDownOpen = true;
            combo.UpdateLayout();
            Pump();

            var popup = combo.Template.FindName("PART_Popup", combo) as Popup;
            var popupPlate = popup?.Child as Border;

            var toggle = combo.Template.FindName("DropDownToggle", combo) as ToggleButton;
            toggle?.ApplyTemplate();
            var toggleBorder = toggle?.Template.FindName("ToggleBorder", toggle) as Border;

            try
            {
                Assert.Multiple(() =>
                {
                    Assert.That(ColorOf(search.Background), Is.EqualTo(palette.Surface),
                        "поле поиска — та же плита Studio.Surface, что и панель (один фон + hairline)");
                    Assert.That(toggleBorder, Is.Not.Null, "у свёрнутой коробки комбобокса нет своего шаблона");
                    Assert.That(ColorOf(toggleBorder.Background), Is.EqualTo(palette.Surface),
                        "свёрнутая коробка комбобокса — та же плита Studio.Surface, что и выпадающий список");
                    Assert.That(ColorOf(search.BorderBrush), Is.EqualTo(palette.Separator),
                        "рамка поля поиска — hairline палитры");
                    Assert.That(popupPlate, Is.Not.Null, "у комбобокса нет своего popup-шаблона");
                    Assert.That(ColorOf(popupPlate.Background), Is.EqualTo(palette.Surface),
                        "плита выпадающего списка — Studio.Surface");
                });
            }
            finally
            {
                combo.IsDropDownOpen = false;
            }
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Hosted_ColumnsReachTheScrollBar()
    {
        StudioThemeColors palette = StudioPalette.For(StudioTheme.Dark);
        LogControlLibrary.Controls.LogViewerControl control = HostInWindow(palette, out Window window);

        try
        {
            AddLogs(control);

            var listView = control.FindName("LogListView") as ListView;
            var gridView = listView?.View as GridView;

            Assert.That(gridView, Is.Not.Null, "список логов обязан показывать GridView");

            double columns = gridView.Columns.Sum(c => c.ActualWidth);

            Assert.That(listView.ActualWidth - columns, Is.LessThanOrEqualTo(10.5),
                "колонки обязаны доходить до скролла: зазор — только место под плоский скролл (10 px). " +
                "Больший зазор — та самая полоса с чужим фоном справа от колонки «Сообщение»");
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Rendered_HeaderAreaEmptyAreaAndRightEdgeAreStudioSurface()
    {
        StudioThemeColors palette = StudioPalette.For(StudioTheme.Dark);
        LogControlLibrary.Controls.LogViewerControl control = HostInWindow(palette, out Window window);

        try
        {
            AddLogs(control);

            var listView = control.FindName("LogListView") as ListView;
            Assert.That(listView, Is.Not.Null, "не найден список логов");

            Point origin = listView.TranslatePoint(new Point(0, 0), control);

            int width = (int)Math.Round(control.ActualWidth);
            int height = (int)Math.Round(control.ActualHeight);
            int listTop = (int)Math.Round(origin.Y);
            int listLeft = (int)Math.Round(origin.X);
            int listWidth = (int)Math.Round(listView.ActualWidth);
            int listHeight = (int)Math.Round(listView.ActualHeight);

            // Кадр целиком: RenderTargetBitmap по под-визуалу с виртуализованным содержимым
            // отдаёт пустоту, поэтому рендерим контрол и берём пиксели по смещениям списка.
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(control);

            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);

            Color At(int x, int y)
            {
                int offset = ((y * width) + x) * 4;
                return Color.FromArgb(pixels[offset + 3], pixels[offset + 2], pixels[offset + 1], pixels[offset]);
            }

            Color header = At(listLeft + (listWidth / 2), listTop + 8);
            Color underLastRow = At(listLeft + (listWidth / 2), listTop + listHeight - 6);
            Color rightEdge = At(listLeft + listWidth - 3, listTop + (listHeight / 2));

            var combo = Descendants<ComboBox>(control).FirstOrDefault();
            var search = Descendants<TextBox>(control)
                .FirstOrDefault(tb => BindingPath(tb, TextBox.TextProperty) == "SearchText");

            Assert.That(combo, Is.Not.Null, "не найден фильтр по виду лога");
            Assert.That(search, Is.Not.Null, "не найдено поле поиска");

            Point comboOrigin = combo.TranslatePoint(new Point(0, 0), control);
            Point searchOrigin = search.TranslatePoint(new Point(0, 0), control);

            Color comboFill = At((int)Math.Round(comboOrigin.X + (combo.ActualWidth * 0.75)), (int)Math.Round(comboOrigin.Y) + 2);
            Color searchFill = At((int)Math.Round(searchOrigin.X + (search.ActualWidth * 0.75)), (int)Math.Round(searchOrigin.Y) + 2);

            Assert.Multiple(() =>
            {
                Assert.That(header, Is.EqualTo(palette.Surface),
                    "шапка колонок — на плите Studio.Surface");
                Assert.That(underLastRow, Is.EqualTo(palette.Surface),
                    "под последней строкой обязана быть плита Studio.Surface, а не подложка док-панели");
                Assert.That(comboFill, Is.EqualTo(palette.Surface),
                    "свёрнутая коробка фильтра — та же плита Studio.Surface (а не светлая плашка SurfaceAlt)");
                Assert.That(searchFill, Is.EqualTo(palette.Surface),
                    "поле поиска — та же плита Studio.Surface (а не светлая плашка SurfaceAlt)");
                Assert.That(rightEdge, Is.EqualTo(palette.Surface),
                    "правый край списка (место под скролл) — тот же Studio.Surface");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Xaml_LevelFilterButtonsAreDarkerWhenChecked()
    {
        string xaml = Read(XamlRelative);
        int start = xaml.IndexOf("x:Key=\"LogLevelToggleButtonStyle\"", StringComparison.Ordinal);
        int end = xaml.IndexOf("x:Key=\"LogLevelToggleButtonFirstStyle\"", StringComparison.Ordinal);

        Assert.That(start, Is.GreaterThan(0), "не найден LogLevelToggleButtonStyle");
        Assert.That(end, Is.GreaterThan(start), "не найдена первая кнопка группы фильтров");

        string style = Regex.Replace(xaml.Substring(start, end - start), "<!--[\\s\\S]*?-->", string.Empty);
        Match checkedTrigger = Regex.Match(style, "Property=\"IsChecked\"[\\s\\S]*?</Trigger>");

        Assert.Multiple(() =>
        {
            Assert.That(style, Does.Not.Contain("Studio.Selected"),
                "прежнее поведение (включённая кнопка светлее, Studio.Selected) инвертировано по замечанию приёмки");
            Assert.That(Regex.IsMatch(style, "Property=\"Background\"\\s+Value=\"\\{DynamicResource Studio\\.SurfaceAlt\\}\""),
                Is.True,
                "выключенный фильтр — приподнятая плашка Studio.SurfaceAlt");
            Assert.That(checkedTrigger.Success, Is.True, "нет триггера IsChecked");
            Assert.That(checkedTrigger.Value, Does.Contain("{DynamicResource Studio.Surface}\""),
                "включённый фильтр — «вдавленная» плита Studio.Surface, а не светлая плашка");
            Assert.That(checkedTrigger.Value, Does.Contain("{DynamicResource Studio.SeparatorStrong}"),
                "рамка включённого фильтра ярче, иначе кнопка растворяется в плите панели");
        });
    }

    [Test]
    public void Hosted_LevelFilterButtonsAreDarkerWhenChecked()
    {
        StudioThemeColors palette = StudioPalette.For(StudioTheme.Dark);
        LogControlLibrary.Controls.LogViewerControl control = HostInWindow(palette, out Window window);

        try
        {
            var toggles = Descendants<ToggleButton>(control).Where(IsLevelFilter).ToList();

            Assert.That(toggles, Has.Count.EqualTo(6), "фильтров по уровням — шесть (Trace…Fatal)");

            foreach (ToggleButton toggle in toggles)
            {
                string level = BindingPath(toggle, ToggleButton.IsCheckedProperty);

                toggle.IsChecked = false;
                Pump();

                Assert.Multiple(() =>
                {
                    Assert.That(ColorOf(toggle.Background), Is.EqualTo(palette.SurfaceAlt),
                        $"{level}: выключенный фильтр — приподнятая плашка Studio.SurfaceAlt");
                    Assert.That(ColorOf(toggle.BorderBrush), Is.EqualTo(palette.Separator),
                        $"{level}: рамка выключенного фильтра — Studio.Separator");
                });

                toggle.IsChecked = true;
                Pump();

                Assert.Multiple(() =>
                {
                    Assert.That(ColorOf(toggle.Background), Is.EqualTo(palette.Surface),
                        $"{level}: включённый фильтр — «вдавленная» плита Studio.Surface (темнее выключенного)");
                    Assert.That(ColorOf(toggle.BorderBrush), Is.EqualTo(palette.SeparatorStrong),
                        $"{level}: рамка включённого фильтра — Studio.SeparatorStrong");
                });
            }
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Rendered_LevelFilterButtonFillFollowsState()
    {
        StudioThemeColors palette = StudioPalette.For(StudioTheme.Dark);
        LogControlLibrary.Controls.LogViewerControl control = HostInWindow(palette, out Window window);

        try
        {
            ToggleButton toggle = Descendants<ToggleButton>(control).FirstOrDefault(IsLevelFilter);

            Assert.That(toggle, Is.Not.Null, "не найдена кнопка фильтра по уровню");

            int width = (int)Math.Round(control.ActualWidth);
            int height = (int)Math.Round(control.ActualHeight);

            Color PlateColor()
            {
                control.UpdateLayout();
                Pump();

                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(control);
                var pixels = new byte[width * height * 4];
                bitmap.CopyPixels(pixels, width * 4, 0);

                Point origin = toggle.TranslatePoint(new Point(0, 0), control);
                int x = (int)Math.Round(origin.X) + 3;
                int y = (int)Math.Round(origin.Y) + 3;
                int offset = ((y * width) + x) * 4;

                return Color.FromArgb(pixels[offset + 3], pixels[offset + 2], pixels[offset + 1], pixels[offset]);
            }

            toggle.IsChecked = false;
            Color off = PlateColor();

            toggle.IsChecked = true;
            Color on = PlateColor();

            Assert.Multiple(() =>
            {
                Assert.That(off, Is.EqualTo(palette.SurfaceAlt),
                    "на экране выключенный фильтр светлее (Studio.SurfaceAlt)");
                Assert.That(on, Is.EqualTo(palette.Surface),
                    "на экране включённый фильтр темнее — плита панели Studio.Surface");
            });
        }
        finally
        {
            window.Close();
        }
    }

    // --- Инфраструктура ---

    private static void AddLogs(LogControlLibrary.Controls.LogViewerControl control)
    {
        control.AddLog(LogControlLibrary.Models.LogLevel.Info, "первая строка лога");
        control.AddLog(LogControlLibrary.Models.LogLevel.Error, "вторая строка лога");
        Pump();
        control.UpdateLayout();
        Pump();
    }

    private static LogControlLibrary.Controls.LogViewerControl HostInWindow(StudioThemeColors palette, out Window window)
    {
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        var control = new LogControlLibrary.Controls.LogViewerControl();

        window = new Window
        {
            Width = 900,
            Height = 320,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            Left = -3000,
            Top = -3000,
            ShowActivated = false,
            Resources = resources,
            Content = control
        };

        window.Show();
        Pump();
        control.UpdateLayout();
        Pump();
        return control;
    }

    private static void Pump()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root == null)
        {
            yield break;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T typed)
            {
                yield return typed;
            }

            foreach (T nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static string BindingPath(DependencyObject target, DependencyProperty property)
    {
        return BindingOperations.GetBinding(target, property)?.Path?.Path;
    }

    private static bool IsLevelFilter(ToggleButton toggle)
    {
        string path = BindingPath(toggle, ToggleButton.IsCheckedProperty);

        return path == "IsTraceVisible"
               || path == "IsDebugVisible"
               || path == "IsInfoVisible"
               || path == "IsWarningVisible"
               || path == "IsErrorVisible"
               || path == "IsFatalVisible";
    }


    private static Color ColorOf(Brush brush)
    {
        Assert.That(brush, Is.Not.Null, "ожидалась кисть палитры, а её нет (DynamicResource не разрешился)");
        return ((SolidColorBrush)brush).Color;
    }

    private static byte AlphaOf(Brush brush)
    {
        Assert.That(brush, Is.Not.Null, "у строки нет фона");
        return ((SolidColorBrush)brush).Color.A;
    }

    private static double Constant(string code, string name)
    {
        Match match = Regex.Match(code, name + @"\s*=\s*([0-9]+(?:\.[0-9]+)?)\s*;");
        Assert.That(match.Success, Is.True, $"не найдена константа {name}");
        return double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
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
