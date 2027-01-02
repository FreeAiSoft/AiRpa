using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Layout.Serialization;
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
            Assert.That(style, Does.Contain("Path=DataContext.IsDesignerEmpty"),
                "критерий «пусто» — студийный: в студии нет открытых документов (MainViewModel.IsDesignerEmpty)");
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

    // --- 1б. Критерий показа заглушки — студийный, а не счётчик вкладок панели. ---

    [Test]
    public void EmptyStateCriterion_ComesFromStudioNotFromPaneChildren()
    {
        List<string> triggers = EmptyStateShowTriggers(DocumentPaneStyle());

        Assert.That(triggers, Is.Not.Empty, "в шаблоне нет триггера, включающего заглушку");

        foreach (string trigger in triggers)
        {
            // Комментарии в шаблоне объясняют, почему критерий не ChildrenCount — их не проверяем.
            string conditions = WithoutComments(trigger);

            Assert.Multiple(() =>
            {
                Assert.That(conditions, Does.Contain("Path=DataContext.IsDesignerEmpty"),
                    "показ заглушки обязан опираться на документы студии (MainViewModel.IsDesignerEmpty): " +
                    "ChildrenCount панели AvalonDock ненулевой и от вкладки без содержимого, и от вкладки NuGet");
                Assert.That(conditions, Does.Contain("Value=\"True\""));
                Assert.That(conditions, Does.Not.Contain("Model.ChildrenCount"),
                    "счётчик вкладок панели не знает про фантомные вкладки — из-за него заглушка и пропадала");
            });
        }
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

    // --- 6б. Критерий «пусто» — студийный: нет открытых документов студии. ---

    [Test]
    public void MainViewModel_IsDesignerEmpty_TracksStudioDocuments()
    {
        var main = new RPA.Models.Main();
        var viewModel = new MainViewModel { Model = main };
        viewModel.InitializeViewModel();

        Assert.That(viewModel.IsDesignerEmpty, Is.True, "ни одного документа — дизайнер пуст");

        var raised = new List<string>();
        viewModel.PropertyChanged += (sender, args) => raised.Add(args.PropertyName);

        RPA.Models.CodeDocument document = RPA.Models.CodeDocument.FromText(@"C:\repo\Main.xaml", "<Grid/>", isDirty: false);
        main.OpenCodeDocuments.Add(document);
        Assert.That(viewModel.IsDesignerEmpty, Is.False, "вкладка редактора кода/XAML — документ студии");
        Assert.That(raised, Does.Contain(nameof(MainViewModel.IsDesignerEmpty)),
            "заглушка обязана узнать о появлении документа");

        main.OpenCodeDocuments.Remove(document);
        Assert.That(viewModel.IsDesignerEmpty, Is.True, "последний документ закрыт — дизайнер снова пуст");

        // Вкладка NuGet — тоже документ студии (открывается в панели документов).
        viewModel.IsNuGetPanelOpen = true;
        Assert.That(viewModel.IsDesignerEmpty, Is.False, "открытая панель NuGet прячет заглушку");
        viewModel.IsNuGetPanelOpen = false;
        Assert.That(viewModel.IsDesignerEmpty, Is.True, "панель NuGet закрыта — заглушка возвращается");

        // Вкладки дизайнеров считаются наравне с редакторами кода/XAML.
        Assert.That(MainViewModel.IsDesignerEmptyFor(designers: 1, codeDocuments: 0, nuGetPanelOpen: false), Is.False,
            "вкладка дизайнера — документ студии");
        Assert.That(MainViewModel.IsDesignerEmptyFor(designers: 0, codeDocuments: 1, nuGetPanelOpen: false), Is.False);
        Assert.That(MainViewModel.IsDesignerEmptyFor(designers: 0, codeDocuments: 0, nuGetPanelOpen: true), Is.False);
        Assert.That(MainViewModel.IsDesignerEmptyFor(designers: 0, codeDocuments: 0, nuGetPanelOpen: false), Is.True);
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
            Assert.That(paneControl.DataContext, Is.SameAs(viewModel),
                "критерий заглушки (DataContext.IsDesignerEmpty) читается из DataContext панели документов");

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

            // Критерий «пусто» студийный: заглушку прячет документ студии (редактор кода/XAML,
            // вкладка дизайнера, панель NuGet), а не вкладка панели AvalonDock.
            RPA.Models.CodeDocument document =
                RPA.Models.CodeDocument.FromText(@"C:\repo\Main.xaml", "<Grid/>", isDirty: false);
            viewModel.OpenCodeDocuments.Add(document);
            paneControl.UpdateLayout();
            Pump();

            Assert.That(host.Visibility, Is.EqualTo(Visibility.Collapsed),
                "открытый документ студии обязан прятать заглушку");

            viewModel.OpenCodeDocuments.Remove(document);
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

    // --- 9. Ф1: раскладка из настроек без панели документов (план Designer_EmptyState_Fix_Plan.md). ---

    [Test]
    public void EmptyState_ShownWhenLayoutRestoredWithoutDocumentPane()
    {
        var viewModel = new MainViewModel { Model = new RPA.Models.Main() };
        viewModel.InitializeViewModel();

        Window window = CreateHostWindow(viewModel, out DockingManager manager);
        window.Show();
        try
        {
            Pump();

            // Раскладка из настроек (ADLayout), в которой панели документов нет: так выглядит
            // раскладка, потерявшая панель при восстановлении, — заглушки не было вообще.
            LayoutRoot restored = DeserializeLayout(LayoutXmlWithoutDocumentPane());
            Assert.That(DocumentPaneLayoutGuard.FindAllDocumentPanes(restored), Is.Empty,
                "в исходной раскладке панели документов нет — иначе страж проверяет не то");

            var docGroup = new LayoutDocumentPane();
            DocumentPaneLayoutGuard.DocumentPaneCheckResult check =
                DocumentPaneLayoutGuard.EnsureMainWindowDocumentPane(restored, docGroup);

            Assert.Multiple(() =>
            {
                Assert.That(check.Repaired, Is.True, "Ф1 обязан вставить панель документов в главное окно");
                Assert.That(check.CreatedPane, Is.False, "вставляется готовая панель студии (docGroup)");
                Assert.That(check.Pane, Is.SameAs(docGroup));
                Assert.That(docGroup.Parent, Is.Not.Null, "docGroup обязан оказаться в раскладке");
                Assert.That(DocumentPaneLayoutGuard.FindMainWindowDocumentPanes(restored), Does.Contain(docGroup));
            });

            manager.Layout = restored;
            Pump();

            ContentControl host = FindEmptyStateHost(manager, docGroup);
            Assert.That(host, Is.Not.Null,
                "панель документов обязана отрисоваться: без LayoutDocumentPaneControl нет и заглушки");
            Assert.That(host.Visibility, Is.EqualTo(Visibility.Visible),
                "пустая панель документов обязана показывать заглушку");
            Assert.That(host.ActualWidth, Is.GreaterThan(100d),
                "заглушке в восстановленной раскладке (ADLayout) обязана достаться ширина: " +
                "пустая панель в группе документов больше не схлопывается в колонку 0 px");

            // Повторная проверка при выполненном инварианте раскладку не трогает.
            DocumentPaneLayoutGuard.DocumentPaneCheckResult again =
                DocumentPaneLayoutGuard.EnsureMainWindowDocumentPane(restored, docGroup);
            Assert.Multiple(() =>
            {
                Assert.That(again.Repaired, Is.False);
                Assert.That(again.Pane, Is.SameAs(docGroup));
            });
        }
        finally
        {
            window.Close();
        }
    }

    // --- 10. Ф1: панель документов плавающего окна не становится docGroup. ---

    [Test]
    public void PrepareLayout_KeepsDocumentPaneInMainWindow()
    {
        // Панель документов живёт в отцепленном окне: в раскладке главного окна её нет.
        LayoutRoot layout = LayoutWithoutMainWindowDocumentPane(out LayoutDocumentPane floatingPane);

        Assert.That(DocumentPaneLayoutGuard.FindMainWindowDocumentPanes(layout), Is.Empty,
            "в главном окне панели документов нет — иначе страж проверяет не то");
        Assert.That(floatingPane.FindParent<LayoutDocumentFloatingWindow>(), Is.Not.Null,
            "панель обязана считаться плавающей");

        // 1. Готовая панель студии (docGroup) ещё нигде не лежит — вставляется как есть.
        var docGroup = new LayoutDocumentPane();
        DocumentPaneLayoutGuard.DocumentPaneCheckResult check =
            DocumentPaneLayoutGuard.EnsureMainWindowDocumentPane(layout, docGroup);

        Assert.Multiple(() =>
        {
            Assert.That(check.Repaired, Is.True, "docGroup обязан попасть в главное окно");
            Assert.That(check.CreatedPane, Is.False, "готовая панель студии переиспользуется");
            Assert.That(check.Pane, Is.SameAs(docGroup));
            Assert.That(check.PanesBefore, Is.EqualTo(1), "в раскладке была ровно одна панель документов");
            Assert.That(check.HadFloatingPane, Is.True, "признак «панель из плавающего окна» уходит в журнал");
            Assert.That(DocumentPaneLayoutGuard.IsInMainWindow(docGroup), Is.True);
            Assert.That(floatingPane.FindParent<LayoutDocumentFloatingWindow>(), Is.Not.Null,
                "пользовательское плавающее окно не разбирается");
        });

        // 2. Панель студии сама лежит в плавающем окне — насильно её не переносим.
        LayoutRoot second = LayoutWithoutMainWindowDocumentPane(out LayoutDocumentPane floatingSecond);
        DocumentPaneLayoutGuard.DocumentPaneCheckResult secondCheck =
            DocumentPaneLayoutGuard.EnsureMainWindowDocumentPane(second, floatingSecond);

        Assert.Multiple(() =>
        {
            Assert.That(secondCheck.CreatedPane, Is.True, "для главного окна создаётся новая панель");
            Assert.That(secondCheck.Pane, Is.Not.SameAs(floatingSecond));
            Assert.That(secondCheck.Pane, Is.Not.Null);
            Assert.That(DocumentPaneLayoutGuard.IsInMainWindow(secondCheck.Pane), Is.True,
                "новая панель лежит в главном окне");
            Assert.That(secondCheck.Pane.Parent, Is.Not.Null);
            Assert.That(floatingSecond.Parent, Is.Not.Null, "панель плавающего окна осталась на месте");
        });
    }

    // --- 11. Ф3: вкладка без содержимого не прячет заглушку (вариант А этапа 4). ---

    [Test]
    public void EmptyState_ShownWhenPaneHasNoVisibleDocuments()
    {
        var viewModel = new MainViewModel { Model = new RPA.Models.Main() };
        viewModel.InitializeViewModel();

        Window window = CreateHostWindow(viewModel, out DockingManager manager);
        window.Show();
        try
        {
            Pump();

            LayoutDocumentPane pane = manager.Layout.Descendents().OfType<LayoutDocumentPane>().First();
            var phantom = new LayoutDocument { Title = "Фантом.xaml" }; // Content == null
            pane.Children.Add(phantom);
            ContentControl host = FindEmptyStateHost(manager, pane);
            Assert.That(host, Is.Not.Null, "хост заглушки не найден");

            // Главный страж дефекта: вкладка без содержимого делает ChildrenCount > 0, но в студии
            // документов нет — заглушка обязана остаться видимой.
            Assert.That(host.Visibility, Is.EqualTo(Visibility.Visible),
                "вкладка панели без содержимого не должна прятать заглушку: критерий — документы студии");

            Assert.That(DocumentPaneLayoutGuard.DropContentlessDocuments(pane, "тест"), Is.EqualTo(1),
                "вкладка без содержимого обязана убираться из панели документов");
            Assert.That(pane.Children, Does.Not.Contain(phantom));

            host = FindEmptyStateHost(manager, pane);
            Assert.That(host.Visibility, Is.EqualTo(Visibility.Visible),
                "без видимых документов заглушка обязана вернуться");
        }
        finally
        {
            window.Close();
        }
    }

    // --- 12. Контроль: вкладка NuGet с содержимым заглушку прячет. ---

    [Test]
    public void EmptyState_HiddenWhenNuGetDocumentOpen()
    {
        var viewModel = new MainViewModel { Model = new RPA.Models.Main() };
        viewModel.InitializeViewModel();

        Window window = CreateHostWindow(viewModel, out DockingManager manager);
        window.Show();
        try
        {
            Pump();

            LayoutDocumentPane pane = manager.Layout.Descendents().OfType<LayoutDocumentPane>().First();
            var nuGet = new LayoutDocument
            {
                ContentId = "NuGet",
                Title = "NuGet",
                Content = new Border()
            };
            pane.Children.Add(nuGet);
            // Панель NuGet — документ студии: так же её помечает MainView.ShowNuGetPanel.
            viewModel.IsNuGetPanelOpen = true;
            Pump();

            Assert.That(DocumentPaneLayoutGuard.DropContentlessDocuments(pane, "тест"), Is.Zero,
                "вкладка с содержимым обязана остаться");

            ContentControl host = FindEmptyStateHost(manager, pane);
            Assert.That(host, Is.Not.Null);
            Assert.That(host.Visibility, Is.EqualTo(Visibility.Collapsed),
                "открытая вкладка NuGet обязана прятать заглушку");
        }
        finally
        {
            window.Close();
        }
    }

    // --- 13. Ф4: в отцепленном окне заглушка не показывается. ---

    [Test]
    public void EmptyState_NotShownInFloatingWindow()
    {
        List<string> showTriggers = EmptyStateShowTriggers(DocumentPaneStyle());

        Assert.That(showTriggers, Is.Not.Empty, "в шаблоне нет триггера, включающего заглушку");

        foreach (string trigger in showTriggers)
        {
            Assert.Multiple(() =>
            {
                Assert.That(trigger, Does.Contain("Path=Model.IsHostedInFloatingWindow"),
                    "показ заглушки обязан требовать «панель не в плавающем окне»: в отцепленном окне " +
                    "DataContext предка-DockingManager не резолвится и хост пуст");
                Assert.That(trigger, Does.Contain("Value=\"False\""),
                    "условие плавающего окна — именно False");
            });
        }
    }

    // --- 14. Этап 1: состояние заглушки пишется в журнал одной строкой на изменение. ---

    [Test]
    public void DockManager_LogsEmptyStateDiagnostics()
    {
        string mainView = Read(@"AiRpaStudio\Views\MainView.xaml.cs");
        string layoutChanged = MethodBody(mainView, "private void DockManager_LayoutChanged");

        Assert.Multiple(() =>
        {
            Assert.That(layoutChanged, Does.Contain("LogEmptyStateDiagnostics();"),
                "диагностика вешается на существующий обработчик смены раскладки");
            Assert.That(mainView, Does.Contain("void LogEmptyStateDiagnostics()"));
            Assert.That(mainView, Does.Contain("EmptyState: panes="));
            Assert.That(mainView, Does.Contain("paneInMainWindow="));
            Assert.That(mainView, Does.Contain("children="));
            Assert.That(mainView, Does.Contain("visibleHost="));
            Assert.That(mainView, Does.Contain("criterion="),
                "в строке обязан быть сам критерий «пусто»: без него причина не читается по журналу");
            Assert.That(mainView, Does.Contain("dataContext="),
                "видно, резолвится ли DataContext панели (MainViewModel) в живой студии");
            Assert.That(mainView, Does.Contain("template="));
            Assert.That(mainView, Does.Contain("content="));
            Assert.That(mainView, Does.Contain("hostSize="));
            Assert.That(mainView, Does.Contain("tabs=["));
            Assert.That(mainView, Does.Contain("HookEmptyStateDiagnostics();"),
                "диагностика обязана подписываться на вкладки и документы: LayoutChanged про них не знает");
            Assert.That(mainView, Does.Contain("_emptyStateDiagnosticsSignature"),
                "строка пишется один раз на изменение состояния, а не на каждый чих раскладки");
            Assert.That(mainView, Does.Not.Contain("WARNING: No document panes found in deserialized layout!"),
                "предупреждение поднято до ошибки с числами найденных панелей");
            Assert.That(mainView, Does.Contain("ERROR: EmptyState/"),
                "потеря панели документов — ошибка, а не предупреждение");
        });

        // Подписи да/нет — ровно как обещано в плане (по ним ищем строку в log.txt).
        Assert.That(MethodBody(mainView, "string HostVisibilityText(bool? visible)"),
            Does.Contain("visible.Value ? \"да\" : \"нет\""),
            "в журнал пишется «да/нет», а не True/False");
    }

    // --- 14б. Критерий читается из DataContext, унаследованного от окна (схема студии). ---

    [Test]
    public void EmptyStateCriterion_ResolvesFromWindowDataContext()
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

        StudioBrushes.ApplyPalette(window.Resources, StudioPalette.Dark);
        window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(
            Read(@"AiRpaStudio\Resources\DesignerEmptyState.xaml")));

        // Как в студии (MainView.xaml): DataContext менеджеру не ставится — он наследуется от окна.
        var manager = new DockingManager { Theme = new MetroTheme() };
        window.Content = manager;

        window.Show();
        try
        {
            Pump();

            LayoutDocumentPane pane = manager.Layout.Descendents().OfType<LayoutDocumentPane>().First();
            LayoutDocumentPaneControl paneControl = FindDescendant<LayoutDocumentPaneControl>(
                manager, control => ReferenceEquals(control.Model, pane));
            Assert.That(paneControl, Is.Not.Null, "панель документов не отрисована");

            Assert.That(paneControl.DataContext, Is.SameAs(viewModel),
                "DataContext панели документов обязан наследоваться от окна: из него читается критерий заглушки");

            ContentControl host = FindEmptyStateHost(manager, pane);
            Assert.That(host, Is.Not.Null, "в панели документов нет хоста заглушки");

            Assert.Multiple(() =>
            {
                Assert.That(host.Content, Is.SameAs(viewModel), "хост получает DataContext окна (MainViewModel)");
                Assert.That(host.ContentTemplate, Is.Not.Null, "DynamicResource шаблона заглушки обязан резолвиться");
                Assert.That(host.Visibility, Is.EqualTo(Visibility.Visible),
                    "без документов студии заглушка обязана быть видна");
            });
        }
        finally
        {
            window.Close();
        }
    }

    // --- 15. Вкладка NuGet помечается документом студии (её прячет заглушку). ---

    [Test]
    public void NuGetPanel_MarksStudioDocumentForCriterion()
    {
        string mainView = Read(@"AiRpaStudio\Views\MainView.xaml.cs");

        Assert.Multiple(() =>
        {
            Assert.That(MethodBody(mainView, "private void ShowNuGetPanel()"), Does.Contain("SetNuGetPanelOpen(true)"),
                "открытие панели NuGet обязано снимать заглушку");
            Assert.That(MethodBody(mainView, "private void NuGetDocument_Closed"), Does.Contain("SetNuGetPanelOpen(false)"),
                "закрытие вкладки NuGet возвращает заглушку");
            Assert.That(MethodBody(mainView, "private void DetachStudioTabHandlers"),
                Does.Contain("SetNuGetPanelOpen(false)"),
                "закрытие проекта снимает вкладку NuGet мимо Closed — флаг обязан сброситься");
            Assert.That(mainView, Does.Contain("viewModel.IsNuGetPanelOpen = open;"),
                "флаг ставится в модели студии (критерий IsDesignerEmpty)");
        });
    }

    // --- 16. Раунд 2 (правки не помогли): диагностика отвечает, почему заглушка не показана. ---

    [Test]
    public void EmptyStateDiagnostics_AnswerWhyStubIsHidden()
    {
        string mainView = Read(@"AiRpaStudio\Views\MainView.xaml.cs");

        Assert.Multiple(() =>
        {
            Assert.That(mainView, Does.Contain("designers="),
                "в журнале обязаны быть документы дизайнеров — первый вход критерия IsDesignerEmpty");
            Assert.That(mainView, Does.Contain("code="),
                "в журнале обязаны быть документы кода/XAML — второй вход критерия IsDesignerEmpty");
            Assert.That(mainView, Does.Contain("nugetOpen="),
                "флаг панели NuGet — третий вход критерия IsDesignerEmpty");
            Assert.That(mainView, Does.Contain("dataContextIsViewModel="),
                "нужно видеть, что DataContext панели — тот же экземпляр MainViewModel, а не другой объект");
            Assert.That(mainView, Does.Contain("paneControls="),
                "нужно видеть, отрисована ли панель документов вообще (и сколько их)");
            Assert.That(mainView, Does.Contain("paneControl="),
                "нужно видеть, найден ли контрол панели студии docGroup среди отрисованных");
            Assert.That(mainView, Does.Contain("hostedInFloatingWindow="),
                "второе условие показа заглушки — панель не в плавающем окне");
            Assert.That(mainView, Does.Contain("headerVisible="),
                "шапка панели показывает, есть ли в панели вкладки");
            Assert.That(mainView, Does.Contain("templateKey="),
                "нужно видеть, резолвится ли ключ шаблона заглушки в ресурсах приложения");
            Assert.That(mainView, Does.Contain("hostIsVisible="),
                "нужно видеть фактическую видимость хоста, а не только его Visibility");
            Assert.That(mainView, Does.Contain("theme="),
                "нужно видеть сборку темы и дату её файла: на старой сборке правки темы не проверяются");
            Assert.That(mainView, Does.Contain("paneSize="),
                "размер самой панели документов: заглушка «видима», а у хоста нулевая ширина — нужен размер панели");
            Assert.That(mainView, Does.Contain("paneParent="),
                "видно, лежит ли панель в LayoutDocumentPaneGroup — это вход LayoutDocumentPane.GetVisibility()");
            Assert.That(mainView, Does.Contain("paneModelVisible="),
                "флаг, который читает LayoutGridControl, ставя колонке панели 0 px");
            Assert.That(mainView, Does.Contain("paneDockWidth="),
                "какая длина была бы у колонки панели, если бы не схлопывание");
            Assert.That(mainView, Does.Contain("groupSize="),
                "размер группы документов вокруг панели");
            Assert.That(mainView, Does.Contain("groupOrientation="),
                "какая ось группы схлопывается: Horizontal — колонка, Vertical — строка");
            Assert.That(mainView, Does.Contain("groupColumnWidth="),
                "прямое измерение колонки панели в группе: 0px — это и есть диагноз «панель схлопнута»");
            Assert.That(mainView, Does.Contain("hostDesired="),
                "что вернул measure хоста: 0 по ширине — нулевой констрейнт, а не пустой шаблон");
            Assert.That(mainView, Does.Contain("Activated += MainView_Activated_ForEmptyState"),
                "снимок пишется при возврате в окно — именно тогда пользователь видит пустую панель");
            Assert.That(mainView, Does.Contain("MainView_Activated_ForEmptyState;"),
                "подписка на активацию окна обязана сниматься при закрытии студии");
            Assert.That(MethodBody(mainView, "internal void LogEmptyStateDiagnostics()"), Does.Contain("catch (Exception"),
                "диагностика не имеет права ронять студию");
        });
    }

    // --- 17. Раунд 3: диагностика измеряет раскладку панели (у заглушки нулевая ширина — ищем, кто её обнулил). ---

    [Test]
    public void EmptyStateDiagnostics_MeasurePaneLayout()
    {
        string mainView = Read(@"AiRpaStudio\Views\MainView.xaml.cs");

        Assert.Multiple(() =>
        {
            Assert.That(MethodBody(mainView, "private void LogEmptyStateState()"),
                Does.Contain("groupControl = FindDocumentPaneGroupControl()"),
                "снимок обязан находить контрол группы документов вокруг панели студии");
            Assert.That(mainView, Does.Contain("private LayoutDocumentPaneGroupControl FindDocumentPaneGroupControl()"),
                "поиск контрола группы — отдельный метод: панель может лежать и вне группы");
            Assert.That(mainView, Does.Contain("private static string GroupCellText("),
                "длина колонки панели в группе считается отдельно: Horizontal — колонка, Vertical — строка");
            Assert.That(mainView, Does.Contain("internal static string DockLengthText(GridLength length)"),
                "длина GridLength печатается читаемо: 0px / 1.5* / auto");
            Assert.That(MethodBody(mainView, "internal void LogEmptyStateDiagnostics()"), Does.Contain("catch (Exception"),
                "диагностика по-прежнему не имеет права ронять студию");
        });

        Assert.Multiple(() =>
        {
            Assert.That(RPA.Views.MainView.DockLengthText(new GridLength(0, GridUnitType.Pixel)), Is.EqualTo("0px"),
                "схлопнутая колонка печатается как 0px — это и есть диагноз");
            Assert.That(RPA.Views.MainView.DockLengthText(new GridLength(1, GridUnitType.Star)), Is.EqualTo("1*"),
                "колонка по умолчанию — 1*");
            Assert.That(RPA.Views.MainView.DockLengthText(new GridLength(1.5, GridUnitType.Star)), Is.EqualTo("1.5*"),
                "дробная звезда печатается с точкой и без хвостовых нулей");
            Assert.That(RPA.Views.MainView.DockLengthText(GridLength.Auto), Is.EqualTo("auto"));
            Assert.That(RPA.Views.MainView.DockLengthText(new GridLength(600, GridUnitType.Pixel)), Is.EqualTo("600px"),
                "фиксированная ширина панели — в пикселях");
        });
    }

    // --- 13. Раунд 4: пустая панель документов главного окна не схлопывается в колонку 0 px. ---

    [Test]
    public void EmptyState_PaneWithNoDocumentsKeepsWidth()
    {
        var viewModel = new MainViewModel { Model = new RPA.Models.Main() };
        viewModel.InitializeViewModel();

        Window window = CreateHostWindow(viewModel, out DockingManager manager);
        window.Show();
        try
        {
            Pump();

            LayoutDocumentPane pane = manager.Layout.Descendents().OfType<LayoutDocumentPane>().First();
            Assert.That(pane.Parent, Is.InstanceOf<LayoutDocumentPaneGroup>(),
                "панель студии лежит в группе документов — это и есть вход LayoutDocumentPane.GetVisibility()");

            var paneControl = FindDescendant<LayoutDocumentPaneControl>(
                manager, control => ReferenceEquals(control.Model, pane));
            ContentControl host = FindEmptyStateHost(manager, pane);
            Assert.That(host, Is.Not.Null, "хост заглушки не найден");

            paneControl.UpdateLayout();
            Pump();

            // Главный страж дефекта «заглушки нет при пустой панели»: пустая панель в группе считалась
            // невидимой, LayoutGridControl отдавал её колонке 0 px — в журнале студии это ровно строка
            // «criterion=пусто, visibleHost=да, paneModelVisible=нет, groupColumnWidth=0px, hostSize=0x579»:
            // заглушка «видима», а рисовать ей негде.
            Assert.Multiple(() =>
            {
                Assert.That(pane.IsVisible, Is.True,
                    "единственная панель документов главного окна обязана оставаться видимой и пустой");
                Assert.That(paneControl.ActualWidth, Is.GreaterThan(100d),
                    "панель документов обязана занимать ширину окна, а не колонку 0 px");
                Assert.That(host.ActualWidth, Is.GreaterThan(100d),
                    "у хоста заглушки обязана быть ширина (hostSize=0x579 — это и был дефект)");
                Assert.That(host.Visibility, Is.EqualTo(Visibility.Visible),
                    "пустая панель документов обязана показывать заглушку");
            });

            // Открытый документ студии прячет заглушку, но сама панель остаётся на месте.
            RPA.Models.CodeDocument document = RPA.Models.CodeDocument.FromText(
                @"C:\repo\Main.xaml", "<Grid/>", isDirty: false);
            viewModel.OpenCodeDocuments.Add(document);
            paneControl.UpdateLayout();
            Pump();

            Assert.Multiple(() =>
            {
                Assert.That(host.Visibility, Is.EqualTo(Visibility.Collapsed),
                    "открытый документ студии обязан прятать заглушку");
                Assert.That(paneControl.ActualWidth, Is.GreaterThan(100d),
                    "вкладка обязана быть видна: панель не схлопывается и с документом");
            });

            viewModel.OpenCodeDocuments.Remove(document);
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

    // --- 14. Контроль: пустая панель в разделённой группе схлопывается по-прежнему. ---

    [Test]
    public void EmptyState_EmptyPaneInSplitGroupStillCollapses()
    {
        var layout = new LayoutRoot();
        layout.RootPanel.Children.Clear();

        var group = new LayoutDocumentPaneGroup { Orientation = Orientation.Horizontal };
        var empty = new LayoutDocumentPane();
        var withDocument = new LayoutDocumentPane();
        group.Children.Add(empty);
        group.Children.Add(withDocument);
        layout.RootPanel.Children.Add(group);

        // Документ приходит в соседнюю панель — как при открытии файла в разделённой раскладке.
        withDocument.Children.Add(new LayoutDocument { Title = "Открытый.xaml", Content = new Border() });

        Assert.Multiple(() =>
        {
            Assert.That(withDocument.IsVisible, Is.True, "панель с документом обязана быть видимой");
            Assert.That(empty.IsVisible, Is.False,
                "пустая панель в разделённой группе схлопывается по-прежнему: место отдаётся панели с документом");
        });
    }

    // --- 15. Правило видимости панели документов и полоса вкладок под заглушкой. ---

    [Test]
    public void EmptyDocumentPane_StaysVisibleForTheMainWindow()
    {
        string pane = Read(@"AvalonDock\Layout\LayoutDocumentPane.cs");

        Assert.Multiple(() =>
        {
            Assert.That(MethodBody(pane, "protected override bool GetVisibility()"),
                Does.Contain("IsOnlyDocumentPaneOfMainWindow()"),
                "видимость пустой панели в группе обязана учитывать «единственная панель главного окна»: " +
                "иначе её колонка получает 0 px");
            Assert.That(MethodBody(pane, "private bool IsOnlyDocumentPaneOfMainWindow()"),
                Does.Contain("IsHostedInFloatingWindow"),
                "панель плавающего окна сворачивается как раньше");
        });
    }

    [Test]
    public void EmptyState_HidesTabStripUnderStub()
    {
        List<string> triggers = EmptyStateShowTriggers(DocumentPaneStyle());

        Assert.That(triggers, Is.Not.Empty, "в шаблоне нет триггера, включающего заглушку");

        foreach (string trigger in triggers)
        {
            Assert.That(WithoutComments(trigger), Does.Contain("TargetName=\"HeaderBorder\""),
                "под заглушкой полосы вкладок нет: макет требует пустую плиту документов");
        }
    }

    // --- Вспомогательное. ---

    /// <summary>Окно тестового хоста: ресурсы студии, пустой DockingManager с темой Metro.</summary>
    private static Window CreateHostWindow(MainViewModel viewModel, out DockingManager manager)
    {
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

        StudioBrushes.ApplyPalette(window.Resources, StudioPalette.Dark);
        window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(
            Read(@"AiRpaStudio\Resources\DesignerEmptyState.xaml")));

        manager = new DockingManager { Theme = new MetroTheme() };
        manager.SetValue(FrameworkElement.DataContextProperty, viewModel);
        window.Content = manager;

        return window;
    }

    /// <summary>Хост заглушки в отрисованной панели документов (<c>null</c> — панель не отрисована).</summary>
    private static ContentControl FindEmptyStateHost(DockingManager manager, LayoutDocumentPane pane)
    {
        manager.UpdateLayout();
        Pump();

        LayoutDocumentPaneControl paneControl = FindDescendant<LayoutDocumentPaneControl>(
            manager, control => ReferenceEquals(control.Model, pane));

        return paneControl == null
            ? null
            : FindDescendant<ContentControl>(paneControl, control => control.Name == "EmptyStateHost");
    }

    /// <summary>Раскладка, в которой нет ни одной панели документов (как после сбоя ADLayout).</summary>
    private static string LayoutXmlWithoutDocumentPane()
    {
        var layout = new LayoutRoot();
        layout.RootPanel.Children.Clear();

        // Центральная группа документов осталась, а сама панель потерялась.
        layout.RootPanel.Children.Add(new LayoutDocumentPaneGroup());

        var anchorableGroup = new LayoutAnchorablePaneGroup();
        var anchorablePane = new LayoutAnchorablePane();
        anchorablePane.Children.Add(new LayoutAnchorable { ContentId = "ProjectManager", Title = "Project" });
        anchorableGroup.Children.Add(anchorablePane);
        layout.RootPanel.Children.Add(anchorableGroup);

        var manager = new DockingManager { Layout = layout };
        var builder = new System.Text.StringBuilder();
        using (var writer = new StringWriter(builder))
        {
            new XmlLayoutSerializer(manager).Serialize(writer);
        }

        return builder.ToString();
    }

    /// <summary>Раскладка, где единственная панель документов лежит в отцепленном окне.</summary>
    private static LayoutRoot LayoutWithoutMainWindowDocumentPane(out LayoutDocumentPane floatingPane)
    {
        var layout = new LayoutRoot();
        layout.RootPanel.Children.Clear();

        floatingPane = new LayoutDocumentPane();
        var floatingGroup = new LayoutDocumentPaneGroup();
        floatingGroup.Children.Add(floatingPane);
        layout.FloatingWindows.Add(new LayoutDocumentFloatingWindow { RootPanel = floatingGroup });

        return layout;
    }

    /// <summary>Раскладка так, как её читает студия: XML в невидимый (staging) DockingManager.</summary>
    private static LayoutRoot DeserializeLayout(string xml)
    {
        var staging = new DockingManager();
        var serializer = new XmlLayoutSerializer(staging);
        serializer.LayoutSerializationCallback += (sender, args) =>
        {
            if (args.Model is LayoutDocument)
            {
                // Как в MainView.PrepareLayout: вкладки ведёт DocGroupHelper, не раскладка.
                args.Cancel = true;
            }
        };

        using (var reader = new StringReader(xml))
        {
            serializer.Deserialize(reader);
        }

        return staging.Layout;
    }

    /// <summary>Тело метода по сигнатуре (браслеты в строках-интерполяциях сбалансированы).</summary>
    private static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"в исходнике нет метода {signature}");

        int open = source.IndexOf('{', start);
        Assert.That(open, Is.GreaterThan(start), $"тело метода {signature} не найдено");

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

        Assert.Fail($"тело метода {signature} не разобрано");
        return string.Empty;
    }

    /// <summary>Триггеры шаблона панели документов, включающие хост заглушки.</summary>
    private static List<string> EmptyStateShowTriggers(string style)
    {
        var triggers = new List<string>();

        foreach (Match trigger in Regex.Matches(style, @"<(DataTrigger|MultiDataTrigger)\b.*?</\1>",
                     RegexOptions.Singleline, TimeSpan.FromSeconds(2)))
        {
            if (trigger.Value.Contains("TargetName=\"EmptyStateHost\""))
            {
                triggers.Add(trigger.Value);
            }
        }

        return triggers;
    }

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
