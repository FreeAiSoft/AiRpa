using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RPA.Controls;
using RPA.Helpers;
using ShellWindowChrome = System.Windows.Shell.WindowChrome;

namespace AiRpaStudio.Tests;

/// <summary>
/// Баг «у редактора выражений в тёмной теме белая шапка»: редактор, который открывается кнопкой «…»
/// в окне «Свойства», живёт в окне WF (<c>WorkflowElementDialogWindow</c>/<c>EditorDialog</c>) — это
/// обычный <see cref="Window"/> с системным заголовком Windows (полоса с «свернуть/развернуть/закрыть»),
/// белым в любой теме. <see cref="WfDesignerTheme"/> до него не достаёт: окно не является потомком
/// <c>DesignerView</c>.
/// </summary>
/// <para>
/// Проверяется <see cref="WfDialogWindowTheme"/>: системный caption снимается
/// (<c>WindowChrome.CaptionHeight = 0</c>), цвета берутся из палитры ключами (DynamicResource —
/// переживает смену темы), содержимое оборачивается в полосу заголовка <see cref="StudioTitleBar"/>
/// 32 px, скругление включается тем же <see cref="WindowCorner"/>, что и у остальных окон.
/// </para>
[Apartment(ApartmentState.STA)]
public class WfDialogWindowThemeTests
{
    [Test]
    public void Apply_NullWindow_ReturnsFalse()
    {
        Assert.That(WfDialogWindowTheme.Apply(null), Is.False);
    }

    [Test]
    public void Apply_RemovesSystemCaption()
    {
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow { Title = "Редактор выражений" };
        window.Content = new Border();

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);

            ShellWindowChrome chrome = ShellWindowChrome.GetWindowChrome(window);
            Assert.Multiple(() =>
            {
                Assert.That(chrome, Is.Not.Null, "без WindowChrome системный caption остаётся белым");
                Assert.That(chrome.CaptionHeight, Is.EqualTo(0d),
                    "CaptionHeight = 0 убирает системную полосу с кнопками свернуть/закрыть");
                Assert.That(chrome.GlassFrameThickness, Is.EqualTo(WfDialogWindowTheme.ShadowGlassFrame),
                    "ненулевой glass оставляет окну системную тень DWM (см. Apply_KeepsDwmShadow)");
                Assert.That(chrome.CornerRadius, Is.EqualTo(new CornerRadius(StudioPalette.WindowCornerRadius)),
                    "радиус окна — из палитры, как у остальных окон студии");
                Assert.That(chrome.ResizeBorderThickness.Left, Is.EqualTo(WfDialogWindowTheme.ResizeBorderThickness),
                    "вместо системного grip окно меняет размер за кромку");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_DrawsStudioTitleBarAndKeepsContent()
    {
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow { Title = "Редактор выражений" };
        var originalContent = new Border { Name = "wfContent" };
        window.Content = originalContent;

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);

            var root = window.Content as Grid;
            Assert.That(root, Is.Not.Null, "содержимое окна оборачивается в Grid");

            StudioTitleBar titleBar = root.Children.OfType<StudioTitleBar>().Single();
            Assert.Multiple(() =>
            {
                Assert.That(Grid.GetRow(titleBar), Is.EqualTo(0));
                Assert.That(root.RowDefinitions[0].Height.Value, Is.EqualTo(WfDialogWindowTheme.TitleBarHeight),
                    "полоса заголовка — 32 px, как у главного окна и диалогов студии");
                Assert.That(root.Children.OfType<Border>().Single(), Is.SameAs(originalContent),
                    "содержимое WF-диалога должно остаться на месте");
                Assert.That(Grid.GetRow(originalContent), Is.EqualTo(1));
                Assert.That(root.RowDefinitions[1].Height.IsStar, Is.True, "содержимое занимает всё остальное место");
                Assert.That(window.Title, Is.EqualTo("Редактор выражений"), "заголовок окна не теряется");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_IsIdempotent()
    {
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = new Border();

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);
            Assert.That(WfDialogWindowTheme.Apply(window), Is.False, "повторный вызов ничего не делает");
            Assert.That(WfDialogWindowTheme.IsApplied(window), Is.True);

            var root = (Grid)window.Content;
            Assert.That(root.Children.OfType<StudioTitleBar>().Count(), Is.EqualTo(1),
                "полоса заголовка не должна дублироваться");
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_WithEmptyContent_StillAddsTitleBar()
    {
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = null;

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);

            var root = window.Content as Grid;
            Assert.That(root, Is.Not.Null);
            Assert.That(root.Children.OfType<StudioTitleBar>().Count(), Is.EqualTo(1));
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_SetsPaletteResources()
    {
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = new Border();

        try
        {
            WfDialogWindowTheme.Apply(window);

            Assert.Multiple(() =>
            {
                // SetResourceReference кладёт отложенную ссылку: значение переживает смену темы.
                Assert.That(window.ReadLocalValue(Control.BackgroundProperty), Is.Not.EqualTo(DependencyProperty.UnsetValue),
                    "фон окна должен браться из палитры (Studio.Surface), а не из системного белого");
                Assert.That(window.ReadLocalValue(Control.ForegroundProperty), Is.Not.EqualTo(DependencyProperty.UnsetValue),
                    "текст окна — Studio.Foreground");
                Assert.That(window.ReadLocalValue(Control.FontFamilyProperty), Is.Not.EqualTo(DependencyProperty.UnsetValue),
                    "шрифт окна — Studio.FontFamily (Roboto)");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void IsWfDialog_RecognizesWfWindowsOnly()
    {
        var wfDialog = new System.Activities.Presentation.WorkflowElementDialogWindow();
        var studioWindow = new Window();

        try
        {
            Assert.Multiple(() =>
            {
                Assert.That(WfDialogWindowTheme.IsWfDialog(wfDialog), Is.True);
                Assert.That(WfDialogWindowTheme.IsWfDialog(studioWindow), Is.False,
                    "окна студии уже на теме студии — их трогать нельзя");
                Assert.That(WfDialogWindowTheme.IsWfDialog(null), Is.False);
            });
        }
        finally
        {
            wfDialog.Close();
            studioWindow.Close();
        }
    }

    [Test]
    public void ExpressionEditor_AppliesThemeToWfDialog()
    {
        // Точка вызова: окно редактора выражений находится при загрузке контрола (там же, где
        // восстанавливается размер окна) — иначе тема к нему не попадёт.
        string source = ReadSource(@"AiRpaStudio\CSharpExpressionEditor\RoslynExpressionEditor.xaml.cs");

        Assert.That(source, Does.Contain("WfDialogWindowTheme.Apply(parentWindow)"),
            "редактор выражений обязан переносить тему на окно WF");
    }

    [Test]
    public void Apply_KeepsDwmShadow()
    {
        // Тень вокруг окна рисует DWM, и её выключает нулевой GlassFrameThickness: замерено на живом
        // окне WF-диалога (Windows 10 21H2) — при Thickness(0) DwmGetWindowAttribute с
        // DWMWA_NCRENDERING_ENABLED даёт 0, extended frame совпадает с GetWindowRect и снаружи окна
        // ровный фон; при (0,0,0,1) NC rendering включён и видно затухание 0x64 → 0x80 на ~24 px.
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = new Border();

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);

            ShellWindowChrome chrome = ShellWindowChrome.GetWindowChrome(window);
            Assert.Multiple(() =>
            {
                Assert.That(chrome.GlassFrameThickness, Is.EqualTo(new Thickness(0, 0, 0, 1)),
                    "1 px glass снизу включает DWM NC rendering — без него тени у окна нет");
                Assert.That(chrome.CaptionHeight, Is.EqualTo(0d),
                    "тень не должна возвращать системный caption");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_ExistingChrome_GetsShadowGlassFrame()
    {
        // У диалога WF может уже быть свой WindowChrome: тогда правится он, а не создаётся новый.
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = new Border();
        ShellWindowChrome existing = new ShellWindowChrome { CaptionHeight = 30, GlassFrameThickness = new Thickness(0) };
        ShellWindowChrome.SetWindowChrome(window, existing);

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(ShellWindowChrome.GetWindowChrome(window), Is.SameAs(existing),
                    "существующий chrome не подменяется");
                Assert.That(existing.CaptionHeight, Is.EqualTo(0d));
                Assert.That(existing.GlassFrameThickness, Is.EqualTo(WfDialogWindowTheme.ShadowGlassFrame),
                    "тень включается и у готового chrome");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_CompensatesHeightForTitleBar()
    {
        // WF ставит диалогу Height = MinHeight (у окна аргументов — 200): без прибавки высоты полосы
        // содержимое сжимается, и окно «прыгает» при первом же клике по таблице.
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = new Border();
        window.Height = 200;
        window.MinHeight = 200;

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(window.Height, Is.EqualTo(200 + WfDialogWindowTheme.TitleBarHeight),
                    "высота окна прибавляет полосу заголовка");
                Assert.That(window.MinHeight, Is.EqualTo(200 + WfDialogWindowTheme.TitleBarHeight),
                    "минимальная высота — тоже, иначе окно сожмётся до прежних 200");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_KeepsHeightWhenWindowHasNoExplicitSize()
    {
        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = new Border();
        window.Height = double.NaN;
        window.MinHeight = 0;

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(double.IsNaN(window.Height) || window.Height > 0, Is.True,
                    "окно без явной высоты (SizeToContent) не должно получить отрицательную высоту");
                Assert.That(window.MinHeight, Is.EqualTo(0d), "нулевой минимум не трогаем");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Hook_IsInstalled()
    {
        WfDialogWindowTheme.Hook();
        Assert.That(WfDialogWindowTheme.IsHooked, Is.True, "проход по окнам WF подключается один раз на процесс");
    }

    [Test]
    public void Hook_ThemesWfDialogOnLoadedWithoutExpressionEditor()
    {
        // Баг: окно аргументов оставалось с системным заголовком, пока в нём не появлялся
        // ExpressionTextBox — то есть до первого клика по «Create Argument». Тема обязана приезжать
        // по Loaded самого окна, без участия редактора выражений.
        WfDialogWindowTheme.Hook();

        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = new Border();

        try
        {
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Assert.That(WfDialogWindowTheme.IsApplied(window), Is.True,
                "окно WF получает тему по Loaded");
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Hook_DoesNotTouchStudioWindows()
    {
        WfDialogWindowTheme.Hook();

        var window = new Window { Content = new Border() };
        try
        {
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Assert.That(WfDialogWindowTheme.IsApplied(window), Is.False,
                "окна студии уже на теме студии — хук их не трогает");
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_ThemesDialogContent()
    {
        // Сквозной путь: окно WF-диалога с таблицей и кнопкой внутри — после Apply и окно, и содержимое
        // на палитре (раньше темизировалось только окно, а таблица и кнопки оставались от Aero2).
        var grid = new DataGrid { AutoGenerateColumns = true };
        grid.Items.Add("строка");
        var button = new Button { Content = "OK" };
        var panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(button);

        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = panel;

        try
        {
            Assert.That(WfDialogWindowTheme.Apply(window, StudioPalette.Dark), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(((SolidColorBrush)grid.Background).Color, Is.EqualTo(StudioPalette.Dark.Surface),
                    "таблица аргументов — на поверхности палитры");
                Assert.That(((SolidColorBrush)button.Background).Color, Is.EqualTo(StudioPalette.Dark.SurfaceAlt),
                    "кнопка диалога — плита палитры");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ThemeContent_ThemesDataGridAndButtons()
    {
        var grid = new DataGrid { AutoGenerateColumns = true };
        grid.Items.Add("строка");
        var button = new Button { Content = "OK" };
        var panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(button);

        WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Dark);

        Assert.Multiple(() =>
        {
            Assert.That(((SolidColorBrush)grid.Background).Color, Is.EqualTo(StudioPalette.Dark.Surface),
                "таблица аргументов — на поверхности палитры, а не на белой плите Aero2");
            Assert.That(((SolidColorBrush)grid.Foreground).Color, Is.EqualTo(StudioPalette.Dark.Foreground),
                "текст таблицы — палитра");
            Assert.That(((SolidColorBrush)button.Background).Color, Is.EqualTo(StudioPalette.Dark.SurfaceAlt),
                "кнопка OK/Cancel — плита палитры вместо #FFDDDDDD системной темы");
            Assert.That(((SolidColorBrush)button.Foreground).Color, Is.EqualTo(StudioPalette.Dark.Foreground));
            Assert.That(((SolidColorBrush)button.BorderBrush).Color, Is.EqualTo(StudioPalette.Dark.SeparatorStrong));
        });
    }

    [Test]
    public void ThemeContent_DoesNotTouchStudioTitleBarButtons()
    {
        // Полоса заголовка студии уже на теме (явный стиль StudioTitleBar): её кнопки перекрашивать нельзя.
        var titleBar = new StudioTitleBar();
        var dialogButton = new Button { Content = "OK" };
        var panel = new StackPanel();
        panel.Children.Add(titleBar);
        panel.Children.Add(dialogButton);

        WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Dark);

        var closeButton = titleBar.FindName("CloseButton") as Button;
        Assert.Multiple(() =>
        {
            Assert.That(closeButton, Is.Not.Null, "кнопка закрытия есть в полосе заголовка");
            Assert.That(((SolidColorBrush)dialogButton.Background).Color, Is.EqualTo(StudioPalette.Dark.SurfaceAlt),
                "кнопка диалога темизируется");
            Assert.That(closeButton.ReadLocalValue(Control.BackgroundProperty), Is.EqualTo(DependencyProperty.UnsetValue),
                "кнопка полосы заголовка студии остаётся на своём стиле");
        });
    }

    [Test]
    public void ThemeContent_RoundsAndGrowsDialogButtons()
    {
        // Кнопки OK/Cancel: системный шаблон рисует прямые углы (замерено на живом окне WF-диалога:
        // корень визуального дерева — Border, CornerRadius = 0,0,0,0, Padding = 1,1,1,1, высота 18,4 px
        // при Roboto 12 pt). Требование: скруглённые углы радиусом палитры и высота +2 px.
        Button themed = CreateDialogButton();
        var themedPanel = new StackPanel();
        themedPanel.Children.Add(themed);

        Button plain = CreateDialogButton();
        var plainPanel = new StackPanel();
        plainPanel.Children.Add(plain);

        plainPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double baseHeight = plainPanel.DesiredSize.Height;

        WfDialogWindowTheme.ThemeContent(themedPanel, StudioPalette.Dark);
        themedPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        _ = themed.ApplyTemplate();
        Border border = themed.Template?.FindName(WfDialogWindowTheme.DialogButtonBorderName, themed) as Border;

        Assert.Multiple(() =>
        {
            Assert.That(themed.Template, Is.SameAs(WfDialogWindowTheme.DialogButtonTemplate),
                "кнопке ставится свой шаблон: скругление триггерами системной темы не задать");
            Assert.That(themedPanel.DesiredSize.Height,
                Is.EqualTo(baseHeight + WfDialogWindowTheme.DialogButtonHeightDelta).Within(0.01),
                "высота кнопки диалога — на 2 px больше кнопки системной темы");
            Assert.That(themed.Padding.Top - plain.Padding.Top,
                Is.EqualTo(1d + WfDialogWindowTheme.DialogButtonTextOffsetY).Within(0.001),
                "сверху — половина прибавки плюс сдвиг текста вниз");
            Assert.That(themed.Padding.Bottom - plain.Padding.Bottom,
                Is.EqualTo(1d - WfDialogWindowTheme.DialogButtonTextOffsetY).Within(0.001),
                "снизу — половина прибавки минус сдвиг: высота кнопки от сдвига не меняется");
            Assert.That(themed.VerticalContentAlignment, Is.EqualTo(VerticalAlignment.Center),
                "текст кнопки центрируется по вертикали (дефолт Control — Top)");
            Assert.That(border, Is.Not.Null, "в шаблоне есть скруглённый Border");
            Assert.That(border.CornerRadius, Is.EqualTo(new CornerRadius(StudioPalette.ButtonCornerRadius)),
                "радиус скругления — из палитры, как у кнопок студии");
            Assert.That(border.BorderThickness, Is.EqualTo(new Thickness(1d)),
                "рамка остаётся hairline 1 px");
        });
    }

    [Test]
    public void ThemeContent_ButtonTextInkIsOpticallyCentered()
    {
        // Оптическое центрирование: у Roboto рамка строки включает выносные элементы, которых у прописных
        // нет, поэтому «по коробке» текст стоит ровно (зазоры 3/3), а чернила глифов оказываются выше
        // центра. Замер рендером: до сдвига чернила занимали строки 5..13 кнопки 21 px (5 сверху, 7 снизу),
        // после сдвига на 1 px — 6/6. Тест рендерит кнопку в битмап и считает зазоры по чернилам.
        Button button = CreateDialogButton();
        var panel = new StackPanel();
        panel.Children.Add(button);

        WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Dark);

        panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        panel.Arrange(new Rect(panel.DesiredSize));
        panel.UpdateLayout();

        int width = (int)Math.Ceiling(panel.ActualWidth);
        int height = (int)Math.Ceiling(panel.ActualHeight);
        RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(panel);

        byte[] pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);

        int topInk = -1;
        int bottomInk = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int offset = ((y * width) + x) * 4;
                int brightness = (pixels[offset] + pixels[offset + 1] + pixels[offset + 2]) / 3;
                if (brightness > 120)
                {
                    if (topInk < 0)
                    {
                        topInk = y;
                    }

                    bottomInk = y;
                    break;
                }
            }
        }

        int gapTop = topInk;
        int gapBottom = height - 1 - bottomInk;

        Assert.That(topInk, Is.GreaterThanOrEqualTo(0), "в кнопке найден текст (светлые пиксели на тёмной плите)");
        Assert.That(gapTop, Is.EqualTo(gapBottom).Within(1),
            $"чернила текста обязаны стоять по центру: зазор сверху {gapTop}, снизу {gapBottom}");
    }

    [Test]
    public void ThemeContent_ButtonHeightGrowsOnce()
    {
        // Повторный проход (смена темы, повторный Apply) не должен наращивать высоту ещё раз.
        Button button = CreateDialogButton();
        var panel = new StackPanel();
        panel.Children.Add(button);

        WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Dark);
        Thickness first = button.Padding;
        WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Light);

        Assert.Multiple(() =>
        {
            Assert.That(button.Padding, Is.EqualTo(first), "отступы кнопки не наращиваются повторно");
            Assert.That(button.Padding.Top, Is.EqualTo(3d), "1 px от темы + 1 px прибавки + 1 px сдвига текста");
        });
    }

    private static Button CreateDialogButton()
    {
        // Копия кнопки из WorkflowElementDialogWindow.xaml (MinWidth 65) в условиях диалога:
        // шрифт студии и размер WF-диалога.
        return new Button
        {
            Content = "OK",
            MinWidth = 65,
            FontFamily = WfThemeStyles.Font,
            FontSize = 12d
        };
    }

    [Test]
    public void ThemeContent_Null_DoesNotThrow()
    {
        Assert.DoesNotThrow(() => WfDialogWindowTheme.ThemeContent(null, StudioPalette.Dark));
        Assert.DoesNotThrow(() => WfDialogWindowTheme.ThemeContent(new StackPanel(), null));
    }

    [Test]
    public void WfDesignerTheme_HooksWfDialogs()
    {
        // Точка подключения: старт приложения и каждая смена темы (WfDesignerTheme.ApplyToApplication).
        string source = ReadSource(@"AiRpaStudio\Helpers\WfDesignerTheme.cs");

        Assert.That(source, Does.Contain("WfDialogWindowTheme.Hook()"),
            "общий проход по окнам WF обязан подключаться там же, где проход по контекстным меню");
    }

    [Test]
    public void ExpressionEditor_KeepsSizeSettingsForExpressionEditorOnly()
    {
        // Настройки ExpressionEditorWidth/Height принадлежат окну редактора выражений (EditorDialog):
        // окно аргументов получает 700×200 от WF и не должно ни читать их, ни писать в них.
        string source = ReadSource(@"AiRpaStudio\CSharpExpressionEditor\RoslynExpressionEditor.xaml.cs");

        Assert.Multiple(() =>
        {
            Assert.That(source, Does.Contain("string.Equals(windowTypeName, \"EditorDialog\", StringComparison.Ordinal)"),
                "размер применяется и запоминается только для EditorDialog");
        });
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
