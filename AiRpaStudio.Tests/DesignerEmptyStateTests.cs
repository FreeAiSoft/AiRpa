using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Themes;
using RPA.Helpers;
using RPA.ViewModels;

namespace AiRpaStudio.Tests;

/// <summary>
/// Стражи заглушки пустой панели документов («клеточка» по макет2.jpg, план —
/// <c>AiRpaStudio\Docs\Designer_EmptyState_Plan.md</c>): хост в шаблоне панели документов, шаблон
/// в ресурсах приложения, тайловая кисть сетки и переключение состояний «проект не открыт» /
/// «файл не открыт».
/// </summary>
[Apartment(ApartmentState.STA)]
public class DesignerEmptyStateTests
{
    private const string TemplateKey = "Studio.EmptyDesigner.Template";

    /// <summary>Ключи подсказки: заголовок, пояснение и подписи двух кнопок каждого состояния.</summary>
    private static readonly string[] HintKeys =
    {
        "lang_designer_empty_no_project_title",
        "lang_designer_empty_no_project_hint",
        "lang_designer_empty_no_document_title",
        "lang_designer_empty_no_document_hint",
        "lang_designer_empty_open_project",
        "lang_designer_empty_new_project",
        "lang_designer_empty_create_activity",
        "lang_designer_empty_open_xaml"
    };

    /// <summary>Команды тулбара/меню, которыми вызываются действия подсказки.</summary>
    private static readonly string[] HintCommands =
    {
        "CmdTryLoadProject",
        "CmdVsNewProjectFromTemplate",
        "CmdAddNewActivityToProject",
        "CmdWorkflowOpen"
    };

    // --- 1. Хост заглушки в шаблоне панели документов. ---

    [Test]
    public void DocumentPaneTemplate_HostsStudioEmptyState()
    {
        string style = DocumentPaneStyle();

        Assert.Multiple(() =>
        {
            Assert.That(style, Does.Contain("x:Name=\"EmptyStateHost\""),
                "в шаблоне панели документов нет хоста заглушки");
            Assert.That(style, Does.Contain($"ContentTemplate=\"{{DynamicResource {TemplateKey}}}\""),
                "хост обязан брать шаблон заглушки у студии: тема на RPA не ссылается");
            Assert.That(style, Does.Contain("x:Name=\"PART_SelectedContentHost\""),
                "AvalonDock ищет презентер содержимого по имени — его нельзя терять");
            Assert.That(style, Does.Contain("Path=Model.ChildrenCount"),
                "источник правды «нет вкладок» — Model.ChildrenCount модели AvalonDock");
            Assert.That(style, Does.Contain("<Setter TargetName=\"EmptyStateHost\""),
                "видимостью заглушки обязан управлять сеттер шаблона (TargetName), а не сам хост");
        });

        // Заглушка обязана лежать ПОД содержимым панели: иначе она перекрыла бы документы,
        // когда триггер ещё не сработал.
        int host = style.IndexOf("x:Name=\"EmptyStateHost\"", StringComparison.Ordinal);
        int content = style.IndexOf("x:Name=\"PART_SelectedContentHost\"", StringComparison.Ordinal);
        Assert.That(host, Is.LessThan(content), "хост заглушки объявлен раньше презентера содержимого");

        // По умолчанию хост свёрнут: при открытых документах заглушка не должна ловить мышь.
        Match hostElement = Regex.Match(style, "<ContentControl x:Name=\"EmptyStateHost\".*?/>",
            RegexOptions.Singleline, TimeSpan.FromSeconds(2));
        Assert.That(hostElement.Success, Is.True, "хост заглушки не разобран");
        Assert.That(hostElement.Value, Does.Contain("Visibility=\"Collapsed\""),
            "хост заглушки обязан стартовать свёрнутым");
    }

    // --- 2. Шаблон заглушки зарегистрирован в ресурсах приложения и живёт на палитре. ---

    [Test]
    public void EmptyStateTemplate_IsRegisteredInAppResources()
    {
        string app = WithoutComments(Read(@"AiRpaStudio\App.xaml"));
        string template = WithoutComments(Read(@"AiRpaStudio\Resources\DesignerEmptyState.xaml"));

        Assert.Multiple(() =>
        {
            Assert.That(app, Does.Contain("Resources/DesignerEmptyState.xaml"),
                "словарь заглушки обязан подключаться в App.xaml: иначе DynamicResource в теме не найдёт шаблон");
            Assert.That(template, Does.Contain($"x:Key=\"{TemplateKey}\""),
                "в словаре нет DataTemplate с ключом, который читает тема");
            Assert.That(template, Does.Contain("{DynamicResource Studio.EmptyDesigner.Grid}"),
                "полотно заглушки — тайловая кисть сетки из StudioBrushes");
            Assert.That(template, Does.Contain("{DynamicResource Studio.EmptyDesigner.Background}"),
                "подложка заглушки — сплошная кисть полотна из StudioBrushes");
            Assert.That(template, Does.Contain("Studio.EmptyDesigner.ButtonStyle"),
                "кнопки подсказки обязаны иметь собственный стиль плиты (без MaterialDesign)");
            Assert.That(template, Does.Not.Contain("MaterialDesign"),
                "заглушка не берёт кисти/стили MaterialDesign");
        });
    }

    // --- 3. Кисти: тайловая сетка и сплошная подложка. ---

    [Test]
    public void StudioBrushes_FillEmptyDesignerGridWithFrozenTileBrush()
    {
        var resources = new ResourceDictionary();

        StudioBrushes.ApplyPalette(resources, StudioPalette.Dark);

        Assert.That(resources.Contains(StudioBrushes.EmptyDesignerGridKey), Is.True, "нет тайловой кисти сетки");
        var tile = resources[StudioBrushes.EmptyDesignerGridKey] as DrawingBrush;
        Assert.That(tile, Is.Not.Null, "кисть сетки обязана быть DrawingBrush (тайлом)");

        double cell = StudioPalette.EmptyDesignerGridCell;

        Assert.Multiple(() =>
        {
            Assert.That(tile.TileMode, Is.EqualTo(TileMode.Tile), "кисть сетки обязана тайлиться");
            Assert.That(tile.ViewportUnits, Is.EqualTo(BrushMappingMode.Absolute),
                "абсолютные единицы: шаг сетки не зависит от DPI-масштаба");
            Assert.That(tile.Viewport, Is.EqualTo(new Rect(0, 0, cell, cell)),
                "плитка равна одной клетке сетки и привязана к углу плиты");
            Assert.That(tile.IsFrozen, Is.True, "кисть-рисунок обязана быть заморожена");
        });

        // Сплошная подложка того же полотна.
        Assert.That(resources.Contains(StudioBrushes.EmptyDesignerCanvasKey), Is.True, "нет подложки заглушки");
        var canvas = resources[StudioBrushes.EmptyDesignerCanvasKey] as SolidColorBrush;
        Assert.That(canvas, Is.Not.Null, "подложка заглушки обязана быть SolidColorBrush");
        Assert.That(canvas.IsFrozen, Is.True);
        Assert.That(canvas.Color, Is.EqualTo(StudioPalette.Dark.EmptyDesignerCanvas));

        // Тайловая кисть не алиас: AliasKeys требует от каждого ключа SolidColorBrush.
        Assert.That(StudioBrushes.AliasKeys, Does.Not.Contain(StudioBrushes.EmptyDesignerGridKey),
            "тайловая кисть не может лежать в AliasKeys");
        Assert.That(StudioBrushes.PatternKeys, Does.Contain(StudioBrushes.EmptyDesignerGridKey));
    }

    [Test]
    public void EmptyDesignerGridBrush_IsRebuiltOnThemeSwitch()
    {
        var resources = new ResourceDictionary();

        StudioBrushes.ApplyPalette(resources, StudioPalette.Dark);
        var dark = (DrawingBrush)resources[StudioBrushes.EmptyDesignerGridKey];
        Color darkCanvas = ((SolidColorBrush)resources[StudioBrushes.EmptyDesignerCanvasKey]).Color;

        StudioBrushes.ApplyPalette(resources, StudioPalette.Light);
        var light = (DrawingBrush)resources[StudioBrushes.EmptyDesignerGridKey];
        Color lightCanvas = ((SolidColorBrush)resources[StudioBrushes.EmptyDesignerCanvasKey]).Color;

        Assert.Multiple(() =>
        {
            Assert.That(ReferenceEquals(dark, light), Is.False, "смена темы обязана пересобрать кисть сетки");
            Assert.That(darkCanvas, Is.EqualTo(StudioPalette.Dark.EmptyDesignerCanvas));
            Assert.That(lightCanvas, Is.EqualTo(StudioPalette.Light.EmptyDesignerCanvas));
            Assert.That(lightCanvas, Is.Not.EqualTo(darkCanvas), "полотно в светлой теме другое");
        });

        // Цвет линии тоже следует за палитрой: он внутри DrawingGroup, поэтому проверяем по кайме кисти.
        Assert.That(GridLineColorOf(dark), Is.EqualTo(StudioPalette.Dark.EmptyDesignerGridLine));
        Assert.That(GridLineColorOf(light), Is.EqualTo(StudioPalette.Light.EmptyDesignerGridLine));
    }

    // --- 4. Сетка действительно рисуется с шагом клетки. ---

    [Test]
    public void EmptyDesignerGridBrush_PaintsLinesWithCellStep()
    {
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, StudioPalette.Dark);
        var tile = (DrawingBrush)resources[StudioBrushes.EmptyDesignerGridKey];

        const int size = 240; // пять клеток по 46 DIP
        var plate = new Border
        {
            Width = size,
            Height = size,
            Background = tile
        };

        var window = new Window
        {
            Width = size,
            Height = size,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Left = -3000,
            Top = -3000,
            Content = plate
        };

        window.Show();
        try
        {
            plate.UpdateLayout();
            Pump();

            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(plate);

            var pixels = new byte[size * size * 4];
            bitmap.CopyPixels(pixels, size * 4, 0);

            // Строка внутри клетки (y = 20): горизонтальных линий в ней нет, видны только вертикальные.
            const int row = 20;
            int canvasLevel = StudioPalette.Dark.EmptyDesignerCanvas.G;

            var centers = new List<double>();
            double weightSum = 0d;
            double weighted = 0d;

            for (int x = 0; x < size; x++)
            {
                int offset = ((row * size) + x) * 4;
                byte blue = pixels[offset];
                byte green = pixels[offset + 1];
                byte red = pixels[offset + 2];
                double level = (red + green + blue) / 3d;

                if (level > canvasLevel + 1)
                {
                    double weight = level - canvasLevel;
                    weightSum += weight;
                    weighted += (x + 0.5d) * weight;
                    continue;
                }

                if (weightSum > 0d)
                {
                    centers.Add(weighted / weightSum);
                    weightSum = 0d;
                    weighted = 0d;
                }
            }

            double cell = StudioPalette.EmptyDesignerGridCell;

            Assert.That(centers.Count, Is.GreaterThanOrEqualTo(4),
                "в строке не найдено линий сетки: кисть не рисует клеточку");

            // Первая линия — кромка плиты (0 DIP), дальше ровно через клетку: как в макете,
            // где первая линия отстоит от внутреннего угла на одну клетку.
            Assert.That(centers[0], Is.EqualTo(0.5d).Within(1d),
                "первая линия сетки привязана к левому верхнему углу плиты");

            for (int i = 1; i < centers.Count; i++)
            {
                Assert.That(centers[i] - centers[i - 1], Is.EqualTo(cell).Within(1.5d),
                    $"шаг сетки ({centers[i - 1]:F1} → {centers[i]:F1}) не равен клетке макета {cell} DIP");
            }
        }
        finally
        {
            window.Close();
        }
    }

    // --- 5. Кнопки подсказки вызывают существующие команды студии. ---

    [Test]
    public void EmptyStateButtons_UseStudioCommands()
    {
        string template = WithoutComments(Read(@"AiRpaStudio\Resources\DesignerEmptyState.xaml"));
        string model = Read(@"AiRpaStudio\Models\Main.cs");

        Assert.That(template, Does.Contain("Command=\"{Binding Cmd}\""),
            "кнопки подсказки вызывают ту же команду Cmd, что и меню студии");

        foreach (string command in HintCommands)
        {
            Assert.That(template, Does.Contain($"CommandParameter=\"{command}\""),
                $"в шаблоне заглушки нет кнопки с командой {command}");
            Assert.That(model, Does.Contain(command),
                $"команда {command} не найдена в модели Main — кнопка была бы мёртвой");
        }

        Assert.That(Regex.Matches(template, "CommandParameter=\"").Count, Is.EqualTo(HintCommands.Length),
            "каждая кнопка подсказки обязана нести свой CommandParameter");
        Assert.That(template, Does.Not.Contain("MessageBox"), "заглушка не показывает MessageBox");
    }

    // --- 6. Состояние «проект открыт» следует за ProjectManager.ProjectFolder. ---

    [Test]
    public void MainViewModel_IsProjectLoaded_TracksProjectFolder()
    {
        var main = new RPA.Models.Main();
        var viewModel = new MainViewModel { Model = main };
        viewModel.InitializeViewModel();

        string saved = main.ProjectManager.ProjectFolder;

        try
        {
            main.ProjectManager.ProjectFolder = null;
            Assert.That(viewModel.IsProjectLoaded, Is.False, "пустая папка проекта — проект не открыт");

            var raised = new List<string>();
            viewModel.PropertyChanged += (sender, args) => raised.Add(args.PropertyName);

            main.ProjectManager.ProjectFolder = @"C:\repos\Demo";
            Assert.That(viewModel.IsProjectLoaded, Is.True, "папка проекта задана — проект открыт");
            Assert.That(raised, Does.Contain(nameof(MainViewModel.IsProjectLoaded)),
                "подсказка обязана узнать о смене состояния проекта");

            main.ProjectManager.ProjectFolder = "   ";
            Assert.That(viewModel.IsProjectLoaded, Is.False, "пробелы — это тоже «проекта нет»");
        }
        finally
        {
            main.ProjectManager.ProjectFolder = saved;
        }
    }

    // --- 7. Локализация подсказки. ---

    [Test]
    public void EmptyStateLocalizationKeys_ExistInBothLanguages()
    {
        string neutral = Read(@"AiRpaStudio\Resources\Main.resx");
        string russian = Read(@"AiRpaStudio\Resources\Main.ru-RU.resx");
        string template = Read(@"AiRpaStudio\Resources\DesignerEmptyState.xaml");

        foreach (string key in HintKeys)
        {
            Assert.That(neutral, Does.Contain($"name=\"{key}\""), $"Main.resx: нет ключа {key}");
            Assert.That(russian, Does.Contain($"name=\"{key}\""), $"Main.ru-RU.resx: нет ключа {key}");
            Assert.That(template, Does.Contain($"{{DynamicResource {key}}}"),
                $"ключ {key} объявлен, но в шаблоне заглушки не используется");
        }
    }

    // --- 8. Живой страж: хост включается по факту отсутствия вкладок. ---

    [Test]
    public void DocumentPane_ShowsEmptyStateHost_OnlyWithoutDocuments()
    {
        var viewModel = new MainViewModel { Model = new RPA.Models.Main() };
        viewModel.InitializeViewModel();

        var window = new Window
        {
            Width = 900,
            Height = 600,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Left = -3000,
            Top = -3000,
            DataContext = viewModel
        };

        // Ресурсы студии кладём в окно (в тестовом хосте Application.Current нет): кисти палитры и
        // словарь заглушки — ровно то, что в студии пишет StudioBrushes и подключает App.xaml.
        StudioBrushes.ApplyPalette(window.Resources, StudioPalette.Dark);
        window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(
            Read(@"AiRpaStudio\Resources\DesignerEmptyState.xaml")));

        var manager = new DockingManager { Theme = new MetroTheme() };
        manager.SetValue(FrameworkElement.DataContextProperty, viewModel);
        window.Content = manager;

        window.Show();
        try
        {
            Pump();

            LayoutDocumentPane pane = manager.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault();
            Assert.That(pane, Is.Not.Null, "у DockingManager нет панели документов");

            var paneControl = FindDescendant<LayoutDocumentPaneControl>(
                manager, control => control.Model == pane);
            Assert.That(paneControl, Is.Not.Null, "панель документов не отрисована");

            var host = FindDescendant<ContentControl>(paneControl, control => control.Name == "EmptyStateHost");
            Assert.That(host, Is.Not.Null, "в панели документов нет хоста заглушки");
            Assert.That(host.Content, Is.SameAs(viewModel), "хост получает DataContext окна (MainViewModel)");

            paneControl.UpdateLayout();
            Pump();

            Assert.That(host.Visibility, Is.EqualTo(Visibility.Visible),
                "без единой вкладки заглушка обязана быть видна");

            // Полотно заглушки — цвет макета (#141519), а не плита панели (AvalonDock_Surface).
            Assert.That(CanvasShare((FrameworkElement)window.Content, StudioPalette.Dark.EmptyDesignerCanvas), Is.GreaterThan(0.5d),
                "пустая панель документов обязана краситься полотном макета, а не плитой панели");

            // Шаблон студии отрисован: в дереве есть плита подсказки.
            Assert.That(FindDescendant<Border>(host, border => border.Name == "HintPlate"), Is.Not.Null,
                "шаблон заглушки не применён");

            var document = new LayoutDocument { Title = "Main.xaml" };
            pane.Children.Add(document);
            paneControl.UpdateLayout();
            Pump();

            Assert.That(host.Visibility, Is.EqualTo(Visibility.Collapsed),
                "открытый документ обязан прятать заглушку");

            pane.Children.Remove(document);
            paneControl.UpdateLayout();
            Pump();

            Assert.That(host.Visibility, Is.EqualTo(Visibility.Visible),
                "после закрытия последнего документа заглушка возвращается");
        }
        finally
        {
            window.Close();
        }
    }

    // --- Вспомогательное. ---

    private static string DocumentPaneStyle()
    {
        string text = Read(@"AvalonDock.Themes.Metro\Theme.xaml");
        int start = text.IndexOf("AvalonDock_ThemeMetro_DocumentPaneControlStyle", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), "в теме нет стиля панели документов");
        int end = text.IndexOf("</ControlTemplate.Triggers>", start, StringComparison.Ordinal);
        Assert.That(end, Is.GreaterThan(start), "шаблон панели документов не разобран");

        return text.Substring(start, end - start);
    }

    /// <summary>Доля пикселей указанного цвета в отрисовке элемента (проверка «панель красится полотном»).</summary>
    private static double CanvasShare(FrameworkElement element, Color color)
    {
        int width = (int)Math.Ceiling(element.ActualWidth);
        int height = (int)Math.Ceiling(element.ActualHeight);
        Assert.That(width, Is.GreaterThan(10), "элемент не разложен");
        Assert.That(height, Is.GreaterThan(10), "элемент не разложен");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);

        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);

        int hits = 0;
        for (int offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset] == color.B && pixels[offset + 1] == color.G && pixels[offset + 2] == color.R)
            {
                hits++;
            }
        }

        return (double)hits / (width * height);
    }

    private static Color GridLineColorOf(DrawingBrush brush)
    {
        var drawing = brush.Drawing as DrawingGroup;
        Assert.That(drawing, Is.Not.Null, "кисть сетки обязана быть собрана из DrawingGroup");

        foreach (GeometryDrawing part in drawing.Children.OfType<GeometryDrawing>())
        {
            if (part.Pen?.Brush is SolidColorBrush pen)
            {
                return pen.Color;
            }
        }

        Assert.Fail("в кисти сетки нет линии (GeometryDrawing с Pen)");
        return default;
    }

    private static void Pump()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static T FindDescendant<T>(DependencyObject root, Func<T, bool> predicate) where T : DependencyObject
    {
        if (root == null)
        {
            return null;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed && predicate(typed))
            {
                return typed;
            }

            T found = FindDescendant(child, predicate);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static string WithoutComments(string xaml)
    {
        return Regex.Replace(xaml, "<!--.*?-->", string.Empty, RegexOptions.Singleline, TimeSpan.FromSeconds(2));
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
