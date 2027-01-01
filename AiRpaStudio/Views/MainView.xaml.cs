using System;
using System.Activities.Presentation;
using System.Activities.Presentation.View;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock.Layout;
using AvalonDock;
using AvalonDock.Layout.Serialization;
using Agent.Mvvm;
using Agent.Models;
using Agent.Toolkit.Wpf.Theming;
using Material.Icons;
using Microsoft.Win32;
using RPA.Controls;
using RPA.Converters;
using RPA.Core;
using RPA.Helpers;
using RPA.Logging;
using RPA.Models;
using RPA.Shared.Models;
using RPA.ViewModels;
using RPA.VsProject;

namespace RPA.Views
{
    /// <summary>
    /// Interaction logic for MainView.xaml
    /// </summary>
    public partial class MainView : Window, IView
    {
        private ObservableCollection<WorkflowDesignerEx> WorkflowDesigners => ((MainViewModel)DataContext).WorkflowDesigners;

        private ToolboxPanel _wfToolbox;
        private DocGroupHelper docGroupHelper;
        private Border WfToolboxBorder;
        private Border WfOutlineViewBorder;
        private Border WfPropertyBorder;
        private readonly PropertyWindowStyleHelper _propertyStyleHelper = new PropertyWindowStyleHelper();

        private LayoutDocumentPane docGroup;

        /// <summary>Активация соседней вкладки при закрытии (правило — <see cref="DocumentTabPolicy"/>).</summary>
        private DocumentTabsCloseCoordinator tabsCloseCoordinator;
        public LogControlLibrary.Controls.LogViewerControl LogViewerControl { get; private set; }
        private ProjectManagerControl projectManagerControl;
        private Border wfProjectBorder;
        private Chat.Views.ChatHostView chatPanel;
        private NuGet.Views.NuGetPanel nuGetPanel;
        private Border localsBorder;
        private LocalsModel localsModel;

        /// <summary>Модель панели «Локальные переменные» для привязки к точке останова (TrackHandler/ActivityRunner).</summary>
        internal LocalsModel LocalsModel => localsModel;
        /// <summary>ContentId вкладки NuGet: по нему панель находится при повторном открытии.</summary>
        private const string NuGetContentId = "NuGet";

        /// <summary>
        /// Открытая панель NuGet: по умолчанию это вкладка панели документов (как менеджер пакетов
        /// в Visual Studio), но сохранённая раскладка может вернуть её и в боковой док — поэтому
        /// тип <see cref="LayoutContent"/>, а не <see cref="LayoutDocument"/>.
        /// </summary>
        private LayoutContent nuGetContent;

        private DispatcherTimer _layoutSaveTimer;
        private bool _resetLayout;

        /// <summary>Путь к файлу, чью вкладку дизайнера надо заменить редактором кода при следующем добавлении код-документа.</summary>
        private string _codeReplacesDesignerPath;

        /// <summary>Путь к файлу, чью вкладку редактора кода надо заменить дизайнером при следующем добавлении вкладки дизайнера.</summary>
        private string _designerReplacesCodePath;
        private bool _paletteRebuildInProgress;

        // Dragging a maximized window by its title bar: armed on left-button press.
        private bool _maximizedDragArmed;
        // Grab point relative to the title bar (DIPs), so the window does not jump after restoring.
        private Point _maximizedDragHeaderPoint;
        // Cursor screen position at press time (DIPs).
        private Point _maximizedDragStartScreen;

        /// <summary>Каркас окна инициализирован (панели созданы, раскладка подготовлена к подъёму).</summary>
        private bool _shellInitialized;

        /// <summary>Раскладка, подготовленная до первого кадра и поднимаемая в DockingManager после него.</summary>
        private AvalonDock.Layout.LayoutRoot _preparedLayoutRoot;

        /// <summary>Результат фоновой пересборки палитры: данные, безопасные для построения вне UI-потока.</summary>
        private sealed class PaletteBuildResult
        {
            internal Core.Generation.ActivityPaletteRegistry Registry;
            internal Core.Workflow.StudioActivityCatalog Catalog;
            internal List<System.Activities.Presentation.Toolbox.ToolboxCategory> ToolboxCategories;
        }

        public MainView()
        {
            StartupTimer.Mark("MainView: конструктор, начало");
            StudioBrushes.ApplyToApplication();
            StudioFonts.ApplyToApplication();
            StartupTimer.Mark("MainView: StudioBrushes + StudioFonts");
            InitializeComponent();
            StartupTimer.Mark("MainView: InitializeComponent()");
            Services.AppSettings.SetDockingManager(dockManager);// DockingManager можно отловить только здесь, такие дела
            StartupTimer.Mark("MainView: SetDockingManager()");

            // П. 3.3: тяжёлые панели и раскладка переносятся в MainView_Loaded (EnsureShellInitialized),
            // чтобы первый рендер view.Show() рисовал только лёгкий каркас окна.
            StartupTimer.Mark("MainView: каркас окна готов (тяжёлые панели отложены до первого кадра)");
        }

        private void InitializeControls()
        {
            // Initialize named borders and controls
            WfToolboxBorder = new Border();
            WfOutlineViewBorder = new Border { Margin = new Thickness(0, 5, 0, 5) };
            WfPropertyBorder = new Border { BorderThickness = new Thickness(0) };
            LogViewerControl = new LogControlLibrary.Controls.LogViewerControl();
            // Этапы загрузки выводятся в панель «Log» (только [Startup]-метки; остальной журнал — log.txt).
            StartupTimer.Attach(message => LogViewerControl.AddLog(LogControlLibrary.Models.LogLevel.Info, message));
            OpenDocumentTimer.Attach(message => LogViewerControl.AddLog(LogControlLibrary.Models.LogLevel.Info, message));
            // Единый канал «файл + панель» для загрузки внешних активностей и их зависимостей:
            // RPA.Logging.Log.Loading пишет в файл и сюда; маршалинг обязателен — события приходят с фоновых потоков.
            RPA.Logging.Log.ControlSink = (level, message) =>
                Dispatcher.BeginInvoke(new Action(() =>
                    LogViewerControl.AddLog((LogControlLibrary.Models.LogLevel)level, message)));

            docGroup ??= new LayoutDocumentPane();
            projectManagerControl = new ProjectManagerControl();
            Binding binding = new Binding("FSNodes");
            _ = BindingOperations.SetBinding(projectManagerControl, ProjectManagerControl.ItemsSourceProperty, binding);
            wfProjectBorder = new Border
            {
                Child = projectManagerControl
            };
            chatPanel = new Chat.Views.ChatHostView();
            // Отступ панели AI-агента от границ дока (5 пикселей со всех сторон).
            chatPanel.Margin = new Thickness(5);
            // Панель «Локальные переменные»: модель данных + контрол, обёрнутый в Border для раскладки.
            localsModel = new LocalsModel();
            LocalsControl localsControl = new LocalsControl { DataContext = localsModel };
            localsBorder = new Border { Child = localsControl };
            StartupTimer.Mark("MainView: InitializeControls: лёгкий каркас панелей");
            RPA.Core.DesignerErrorReporter.Captured += OnDesignerErrorCaptured;
            RPA.Core.DesignerErrorReporter.SendRequested += OnDesignerErrorSendRequested;
            // Route chat diagnostics to the studio log (viewed via LogControlLibrary).
            Chat.Services.OutputWindowService.WriteSink = message => Log.Write(message);
            Chat.Services.ChatLog.Sink = message => Log.Write(message);
            // Сетевая диагностика панели NuGet — в тот же журнал: поиск, скачивание .nupkg, README.
            RPA.NuGet.Services.NuGetLog.Sink = message => Log.Write(message);
            // The chat resolves the current project folder for agent tools + MSBuild feedback.
            Chat.Services.ChatEnvironment.SolutionPathProvider = () => ProjectManager.GetInstance().ProjectFolder;
            // Каталог активностей для агента (AG-01) больше не строится здесь синхронно:
            // первый прогон палитры/каталога перенесён в фон (RefreshActivityPaletteAsync → InstallActivityCatalog).
            // Структура процесса для агента (AG-03): дерево активностей с адресами, аргументами и ошибками WF.
            Chat.Services.ChatEnvironment.WorkflowOutline = Core.Workflow.StudioWorkflowOutlineService.Default;
            // Мост правок открытого процесса (AG-02): пачки правок модели конструктора с историей отмены.
            Chat.Services.ChatEnvironment.WorkflowEditing = Core.Workflow.StudioWorkflowEditingService.Default;
            // Гейт валидации XAML для агента (AG-07): editor проверяет записанный .xaml тем же гейтом, что и генерация.
            Chat.Services.ChatEnvironment.WorkflowXamlGate = Core.Generation.StudioWorkflowXamlGate.Default;
            // Мост «чат ↔ встроенный MCP» (план «3 галочки»): палитра, JSON AST, code-first вызываются
            // агентом in-process поверх singleton RpaMcpServer (без транспорта stdio/http).
            Chat.Services.ChatEnvironment.WorkflowMcpBridge =
                new RPA.Mcp.StudioWorkflowMcpBridge(RPA.Mcp.RpaMcpServer.Default);

            // Обновление палитры после создания активности (AG-08): студия загружает собранную сборку в домен,
            // добавляет её типы в палитру, сбрасывает кэши каталога и реестра и пересобирает панель «Активности».
            Chat.Services.ChatEnvironment.ActivityPaletteNotifier = Core.Generation.StudioActivityPaletteNotifier.Create(RefreshActivityPalette);
            // Прогон тест-кейсов ТЗ (волна 8, TZ-08): прогонщик за контрактом IWorkflowRunService — движок студии,
            // позже тот же контракт закроет RpaRunner.exe (OR-02) без правок карточки.
            Chat.Services.ChatEnvironment.WorkflowRun = Core.Workflow.StudioWorkflowRunService.Default;
            // Структура открытого документа важнее файла: правки AG-02 живут в модели до сохранения.
            Core.Workflow.StudioWorkflowOutlineService.LiveOutlineSource = (path, depth, includeArguments) =>
                Chat.Services.ChatEnvironment.WorkflowEditing.GetLiveOutline(path, depth, includeArguments);
            StartupTimer.Mark("MainView: InitializeControls: среда чата/агента");

            // Theme: the studio window follows the chat theme (single source of truth).
            // Порядок смены темы задан явно: студия пересобирает палитру Studio.* (ThemeApplying)
            // ДО того, как ChatHostView применит AgentThemeManager.Apply (Theme.*).
            // Иначе ChatControl прочитает кисти предыдущей темы и чат отстанет на один переключатель.
            // Тему AgentToolkit (Theme.*) при этом ведёт хост: режим Auto + трансляция в AgentThemeManager,
            // чтобы встроенный список сообщений/карточки перекрашивались вместе со студией.
            AgentThemeManager.SetMode(AgentThemeMode.Auto);
            chatPanel.ThemeApplying = ApplyStudioAndToolkitTheme;

            chatPanel.ThemeChanged += OnChatThemeChanged;
            ApplyStudioAndToolkitTheme(chatPanel.Theme);
            // ChatHostView загружает сохранённую тему из настроек и применяет её к студии.

            // ReapplyTheme больше не нужен: ChatControl перекрашивается через DynamicResource Theme.*.

            _ = ThemeToggleButton.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding(nameof(Chat.Views.ChatHostView.IsDarkTheme))
                {
                    Source = chatPanel,
                    Mode = BindingMode.TwoWay
                });

            StartupTimer.Mark("MainView: InitializeControls: тема");
            nuGetPanel = new NuGet.Views.NuGetPanel();
            // Выбор источника пакетов персистится на воркспейс: панель не знает про студию и настройки,
            // поэтому хост подключает чтение/запись через хуки.
            nuGetPanel.ViewModel.LoadSelectedSourceUrl = () =>
                NuGetSourceSelectionStore.Read(
                    Properties.Settings.Default.NuGetSelectedSources,
                    ProjectManager.GetInstance().ProjectFolder);

            nuGetPanel.ViewModel.SaveSelectedSourceUrl = url =>
            {
                Properties.Settings.Default.NuGetSelectedSources =
                    NuGetSourceSelectionStore.Write(
                        Properties.Settings.Default.NuGetSelectedSources,
                        ProjectManager.GetInstance().ProjectFolder,
                        url);
                Properties.Settings.Default.Save();
            };

            // Список источников проекта живёт в собственном JSON-хранилище студии
            // (%AppData%\AiRpaStudio\NuGet\nuget_sources.json), а не в NuGet.Config проекта.
            nuGetPanel.ViewModel.LoadProjectSources = () =>
                NuGetProjectSourcesStore.Read(
                    ReadNuGetProjectSourcesJson(),
                    ProjectManager.GetInstance().ProjectFolder);

            nuGetPanel.ViewModel.SaveProjectSources = sources =>
            {
                NuGetPaths.EnsureDirectories();
                string json = NuGetProjectSourcesStore.Write(
                    ReadNuGetProjectSourcesJson(),
                    ProjectManager.GetInstance().ProjectFolder,
                    sources);
                File.WriteAllText(NuGetPaths.ProjectSourcesFile, json);
            };

            // Re-detect the .csproj whenever the current studio project folder changes.
            ProjectManager.GetInstance().PropertyChanged += OnProjectManagerPropertyChanged;
            // После install/uninstall пакета перечитываем References и активности в палитре.
            nuGetPanel.ViewModel.ProjectChanged += OnNuGetProjectChanged;
            _ = nuGetPanel.SetProjectFolder(ProjectManager.GetInstance().ProjectFolder);
            StartupTimer.Mark("MainView: InitializeControls: NuGet-панель");
        }

        private void OnProjectManagerPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ProjectManager.ProjectFolder))
            {
                // Этап 0 (Performance_Fix_Plan.md): не блокируем появление окна. Тяжёлая
                // инициализация NuGet-панели (LoadSources → SelectedSource → SearchAsync) и сканирование
                // активностей пакетов (Assembly.LoadFrom + GetTypes + пересборка палитры) откладываются
                // до ApplicationIdle — окно успевает отрисоваться до старта дорогой работы.
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    _ = nuGetPanel.SetProjectFolder(ProjectManager.GetInstance().ProjectFolder);
                    ScanNuGetActivities(nuGetPanel?.ViewModel?.ProjectPath);
                }));
            }
        }

        private static string ReadNuGetProjectSourcesJson()
        {
            return File.Exists(NuGetPaths.ProjectSourcesFile)
                ? File.ReadAllText(NuGetPaths.ProjectSourcesFile)
                : null;
        }


        private void OnChatThemeChanged()
        {
            // Палитра Studio.* пересобрана в ChatViewModel.ThemeApplying — до того, как контрол сменил
            // свой словарь. Здесь остаётся перекраска открытых документов и панелей; повторный
            // ApplyTheme дал бы второй полный прогон темы на каждый клик.
            ReapplyWorkflowControlThemes();
        }

        /// <summary>
        /// Применяет тему студии и транслирует её в тулкит AgentToolkit (ключи <c>Theme.*</c>) одним
        /// вызовом. Порядок обязателен: сначала <c>AppSettings.ApplyTheme</c> пересобирает <c>Studio.*</c>,
        /// затем <c>AgentThemeManager.Apply</c> пересобирает <c>Theme.*</c> — иначе встроенные контролы
        /// AgentToolkit (список сообщений, карточки) отстают на один переключатель.
        /// </summary>
        private void ApplyStudioAndToolkitTheme(StudioTheme theme)
        {
            Services.AppSettings.ApplyTheme(theme);
            AgentThemeManager.Apply(theme.ToName());
        }

        /// <summary>После изменения NuGet-пакетов перечитываем References и активности пакетов на UI-потоке.</summary>
        private void OnNuGetProjectChanged(object sender, string projectPath)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnNuGetProjectChanged(sender, projectPath)));
                return;
            }

            ProjectManager.GetInstance().RefreshVsProject(projectPath);
            ScanNuGetActivities(projectPath);
        }

        /// <summary>
        /// Сканирует NuGet-пакеты проекта и, если нашлись активности, пересобирает панель «Активности».
        /// Вызывается и при изменении пакетов, и при загрузке/смене проекта — чтобы активности из уже
        /// установленных пакетов появлялись в тулбоксе автоматически, без перезапуска студии.
        /// </summary>
        private void ScanNuGetActivities(string projectPath)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => ScanNuGetActivities(projectPath)));
                return;
            }

            if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
                return;

            // Этап 3 (Performance_Fix_Plan.md): сканирование пакетных активностей
            // (Assembly.LoadFrom + GetTypes) — это CPU/IO, поэтому выполняется в фоне, а не на
            // UI-потоке. На UI-поток возвращается только результат (Changed), и лишь там
            // пересобирается панель «Активности».
            _ = ScanNuGetActivitiesAsync(projectPath);
        }

        private async Task ScanNuGetActivitiesAsync(string projectPath)
        {
            var result = await Task.Run(() => new Core.Workflow.NuGetActivityPaletteLoader().LoadFromProject(projectPath));

            if (result?.Changed == true)
            {
                RefreshActivityPalette();
            }
        }

        /// <summary>Стиль «Недавних проектов», объявленный в XAML: эталонную базу ему подставляет код.</summary>
        private Style recentProjectsDeclaredStyle;

        /// <summary>
        /// Верхнее меню на эталонном стиле студии (Menu_Style_Unification_Plan.md, этап 4): выпадающая
        /// панель и её пункты — как у контекстного меню WF-дизайнера, шапки полосы (Файл / Настройки /
        /// Инструменты) сохраняют свои XAML-шаблоны.
        /// <para>
        /// «Недавние проекты» наполняются привязкой и объявляют свой контейнерный стиль, поэтому его
        /// база (<see cref="StudioMenuTheme.MenuItemStyle"/>) подставляется здесь: <c>BasedOn</c> не
        /// принимает <c>{DynamicResource …}</c>, а на каждой смене темы обёртка собирается заново —
        /// иначе пункты остались бы на кистях прежней палитры.
        /// </para>
        /// </summary>
        private void ApplyMainMenuTheme()
        {
            StudioThemeColors palette = StudioPalette.Active ?? StudioPalette.Dark;

            if (RecentProjectsMenuItem != null)
            {
                if (recentProjectsDeclaredStyle == null)
                {
                    recentProjectsDeclaredStyle = RecentProjectsMenuItem.ItemContainerStyle;
                }

                Style rebased = StudioMenuTheme.Rebase(recentProjectsDeclaredStyle, palette);
                if (rebased != null)
                {
                    RecentProjectsMenuItem.ItemContainerStyle = rebased;
                }
            }

            StudioMenuTheme.ApplyBar(MainMenu, palette);
        }

        private void ReapplyWorkflowControlThemes()
        {
            ApplyMainMenuTheme();

            // Дерево проекта: шесть его контекстных меню — ресурсы контрола, поэтому тему ставит сам
            // контрол (Menu_Style_Unification_Plan.md, этап 5); смена темы обязана пересобрать и их.
            projectManagerControl?.ApplyMenuTheme();

            _wfToolbox?.ApplyTheme();

            // Поверхность каждого открытого дизайнера (F-04): ключи палитры + дефолтные цвета WF,
            // пришедшие через StaticResource, заменяются по значению.
            foreach (WorkflowDesignerEx designer in WorkflowDesigners)
            {
                WfDesignerTheme.Apply(designer.View as FrameworkElement);
            }
            WfVisualTreeThemer.ApplyWhenLoaded(WfOutlineViewBorder?.Child as FrameworkElement);

            if (WfPropertyBorder?.Child is UIElement propertyInspector)
            {
                _propertyStyleHelper.SetPropertyStyles(propertyInspector);
            }

            // Редакторы кода и XAML (этап 12): фон, текст и подсветка по схеме Visual Studio.
            foreach (CodeEditorView codeEditor in docGroup.Children
                .OfType<LayoutDocument>()
                .Select(document => document.Content)
                .OfType<CodeEditorView>())
            {
                codeEditor.ApplyTheme();
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            // Скругление главного окна (W-01): DWM на Windows 11; на Windows 10 углы режет region
            // из WindowChrome.CornerRadius, заданного в XAML радиусом палитры.
            _ = WindowCorner.Enable(this);
        }

        private void MainView_StateChanged(object sender, EventArgs e)
        {
            ApplyMaximizeMargin();

            if (MaximizeIcon == null)
            {
                return;
            }

            bool maximized = WindowState == WindowState.Maximized;
            MaximizeIcon.Kind = maximized ? MaterialIconKind.WindowRestore : MaterialIconKind.WindowMaximize;
            MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
        }

        private void ApplyMaximizeMargin()
        {
            if (RootGrid == null)
            {
                return;
            }

            // В развёрнутом состоянии рамка окна уходит за границы экрана на толщину
            // ResizeBorderThickness (см. MainView.xaml), поэтому контент по краям срезается.
            RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(6) : new Thickness(0);
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            if (WindowState != WindowState.Maximized)
            {
                DragMove();
                return;
            }

            // Maximized window: DragMove() throws InvalidOperationException, so arm the drag
            // and restore the window under the cursor in MouseMove.
            var titleBar = sender as UIElement;
            if (titleBar == null)
            {
                return;
            }

            _maximizedDragArmed = true;
            _maximizedDragHeaderPoint = e.GetPosition(titleBar);
            _maximizedDragStartScreen = ToDip(titleBar.PointToScreen(_maximizedDragHeaderPoint));
            titleBar.CaptureMouse();
        }

        private void TitleBar_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_maximizedDragArmed)
            {
                return;
            }

            var titleBar = sender as UIElement;
            if (titleBar == null)
            {
                return;
            }

            Point currentScreen = ToDip(titleBar.PointToScreen(e.GetPosition(titleBar)));
            Vector delta = currentScreen - _maximizedDragStartScreen;

            // A plain click must not restore the window: wait for the system drag threshold.
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            EndMaximizedDrag(titleBar);

            // Restore the window so the grabbed point stays under the cursor, then hand off to DragMove().
            WindowState = WindowState.Normal;
            UpdateLayout();

            Left = currentScreen.X - _maximizedDragHeaderPoint.X;
            Top = currentScreen.Y - _maximizedDragHeaderPoint.Y;

            DragMove();
        }

        private void TitleBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_maximizedDragArmed)
            {
                EndMaximizedDrag(sender as UIElement);
            }
        }

        private void EndMaximizedDrag(UIElement titleBar)
        {
            _maximizedDragArmed = false;
            if (titleBar != null && titleBar.IsMouseCaptured)
            {
                titleBar.ReleaseMouseCapture();
            }
        }

        /// <summary>Converts PointToScreen device pixels to DIPs for correct Left/Top under Windows scaling.</summary>
        private Point ToDip(Point devicePoint)
        {
            PresentationSource source = PresentationSource.FromVisual(this);
            return source?.CompositionTarget != null
                ? source.CompositionTarget.TransformFromDevice.Transform(devicePoint)
                : devicePoint;
        }

        private void TitleBarMinimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void TitleBarMaximize_Click(object sender, RoutedEventArgs e)
        {
            ToggleMaximize();
        }

        private void TitleBarClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        /// <summary>
        /// Пересборка панели «Активности» после появления новой библиотеки (карточка <c>AG-08</c>).
        /// Панель — элемент WPF, поэтому подмена содержимого идёт на UI-потоке; счётчик панели сбрасывает
        /// сам <see cref="WFToolboxHelper.Build"/>. Сохранение скролла/выделения и кнопка «Обновить» — UI-08.
        /// </summary>
        private void RefreshActivityPalette()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RefreshActivityPalette));
                return;
            }

            _ = RefreshActivityPaletteAsync();
        }

        private async Task RefreshActivityPaletteAsync()
        {
            if (_paletteRebuildInProgress)
            {
                return;
            }
            _paletteRebuildInProgress = true;

            if (_wfToolbox == null)
            {
                _wfToolbox = new ToolboxPanel();
                WfToolboxBorder.Child = _wfToolbox;
            }

            _wfToolbox.ShowLoading();

            try
            {
                Stopwatch sw = Stopwatch.StartNew();
                Log.Write($"[Palette] RefreshActivityPalette: начало (поток {Thread.CurrentThread.ManagedThreadId}, UI-поток={Dispatcher.CheckAccess()})");

                PaletteBuildResult result = await Task.Run(BuildPaletteModel);
                Log.Write($"[Palette] BuildPaletteModel (фон): +{sw.ElapsedMilliseconds} ms");

                _wfToolbox.SetToolboxControl(new WFToolboxHelper().BuildControl(result.ToolboxCategories));
                Log.Write($"[Palette] WFToolboxHelper.BuildControl + SetToolboxControl: +{sw.ElapsedMilliseconds} ms");

                _wfToolbox.ApplyTheme();
                Log.Write($"[Palette] ApplyTheme: +{sw.ElapsedMilliseconds} ms");

                InstallActivityCatalog(result);
                Log.Write($"[Palette] InstallActivityCatalog: +{sw.ElapsedMilliseconds} ms");

                Log.Write($"Палитра «Активности» пересобрана: появилась новая библиотека активностей. (всего {sw.ElapsedMilliseconds} ms)");
            }
            finally
            {
                _paletteRebuildInProgress = false;
                _wfToolbox?.HideLoading();
            }
        }

        private PaletteBuildResult BuildPaletteModel()
        {
            IReadOnlyList<Core.Generation.ActivityPaletteCategory> categories =
                Core.Generation.StudioActivityPalette.Categories();

            var registry = new Core.Generation.ActivityPaletteRegistry(categories);
            registry.PersistDiskCache();
            var catalog = new Core.Workflow.StudioActivityCatalog(categories, registry);

            Dictionary<Type, string> displayNames = registry.All
                .ToDictionary(descriptor => descriptor.Type, descriptor => descriptor.DisplayName);

            return new PaletteBuildResult
            {
                Registry = registry,
                Catalog = catalog,
                // Отображаемые имена берём из уже построенного реестра (в т.ч. из дискового кэша),
                // чтобы CreateCategory не рефлексировал атрибуты типов повторно (дорого на Browser/OS).
                ToolboxCategories = new WFToolboxHelper().BuildModel(categories, displayNames)
            };
        }

        private void InstallActivityCatalog(PaletteBuildResult result)
        {
            Core.Generation.ActivityPaletteRegistry.Install(result.Registry);
            Core.Workflow.StudioActivityCatalog.Install(result.Catalog);
            Chat.Services.ChatEnvironment.ActivityCatalog = result.Catalog;
        }



        private LayoutRoot PrepareLayout()
        {
            // Try to load layout from saved settings
            if (!string.IsNullOrEmpty(Properties.Settings.Default.ADLayout))
            {
                try
                {
                    // Десериализация в невидимый (staging) DockingManager: XmlLayoutSerializer сам
                    // присваивает Layout менеджеру, а подъём доков в реальный dockManager откладывается
                    // до первого кадра (п. 3.3).
                    DockingManager staging = new DockingManager();
                    XmlLayoutSerializer layoutSerializer = new XmlLayoutSerializer(staging);

                    // Set up the callback to restore content during deserialization
                    layoutSerializer.LayoutSerializationCallback += (s, args) =>
                    {
                        // Restore content based on ContentId or Title
                        string contentId = args.Model.ContentId;

                        if (contentId == "ProjectManager" || args.Model.Title == (FindResource("lang_main_project") as string))
                        {
                            args.Content = wfProjectBorder;
                        }
                        else if (contentId == "Activities" || args.Model.Title == (FindResource("lang_main_activities") as string))
                        {
                            args.Content = WfToolboxBorder;
                        }
                        else if (contentId == "Outline" || args.Model.Title == (FindResource("lang_main_outline") as string))
                        {
                            args.Content = WfOutlineViewBorder;
                        }
                        else if (contentId == "Properties" || args.Model.Title == (FindResource("lang_main_activity_properties") as string))
                        {
                            args.Content = WfPropertyBorder;
                        }
                        else if (contentId == "Log" || args.Model.Title == (FindResource("lang_main_log") as string))
                        {
                            args.Content = LogViewerControl;
                        }
                        else if (contentId == "Chat" || contentId == "AIChat")
                        {
                            args.Content = chatPanel;
                            // Легаси-раскладки сохраняли панель чата под ContentId="AIChat".
                            // Нормализуем к текущему "Chat", чтобы ActivateChatPanel() находил её
                            // по актуальному идентификатору (иначе панель остаётся пустой).
                            args.Model.ContentId = "Chat";
                        }
                        else if (contentId == "Locals" || args.Model.Title == (FindResource("lang_main_locals") as string))
                        {
                            args.Content = localsBorder;
                        }

                        // NuGet открывается вкладкой панели документов (как менеджер пакетов VS).
                        // Ветка обязана стоять до отмены LayoutDocument ниже: иначе сохранённая
                        // вкладка NuGet не восстановится при старте студии.
                        else if (contentId == "NuGet")
                        {
                            args.Content = nuGetPanel;
                            args.Model.CanClose = true; // гарантия: крестик закрытия у вкладки NuGet виден всегда
                            nuGetContent = args.Model as LayoutContent;
                        }

                        // Handle document pane
                        if (args.Model is LayoutDocument)
                        {
                            // Documents will be managed by docGroupHelper
                            args.Cancel = true;
                        }
                    };

                    // Deserialize the layout
                    using (StringReader stringReader = new StringReader(Properties.Settings.Default.ADLayout))
                    {
                        layoutSerializer.Deserialize(stringReader);
                    }

                    // Find and assign docGroup
                    List<LayoutDocumentPane> documentPanes = FindAllDocumentPanes(staging.Layout);
                    if (documentPanes.Count > 0)
                    {
                        docGroup = documentPanes[0];
                    }
                    else
                    {
                        Log.Write("WARNING: No document panes found in deserialized layout!");
                    }

                    LayoutRoot prepared = staging.Layout;

                    // Отсоединяем раскладку от невидимого staging-менеджера: иначе LayoutItem-ы и
                    // логические дочерние элементы останутся привязаны к нему, и перенос в реальный
                    // dockManager упадёт с «уже является логическим дочерним элементом».
                    staging.Layout = new LayoutRoot { RootPanel = new LayoutPanel() };

                    return prepared;

                }
                catch (Exception ex)
                {
                    // If deserialization fails, fall back to default layout
                    Log.Write($"Failed to load saved layout: {ex}. Using default layout.");
                }
            }
            else
            {
                Log.Write("No saved layout found (ADLayout is empty), creating default layout");
            }

            // Create default layout
            return CreateDefaultLayout();

        }

        /// <summary>
        /// Отложенная инициализация тяжёлых панелей и подготовка раскладки (п. 3.3): вызывается в
        /// <see cref="MainView_Loaded"/> до создания <see cref="DocGroupHelper"/>, чтобы <c>docGroup</c>
        /// был финализирован до восстановления вкладок.
        /// </summary>
        private void EnsureShellInitialized()
        {
            if (_shellInitialized)
            {
                return;
            }
            _shellInitialized = true;

            InitializeControls();
            StartupTimer.Mark("MainView: InitializeControls()");

            _preparedLayoutRoot = PrepareLayout();
            StartupTimer.Mark("MainView: PrepareLayout()");

            // Подъём доков откладывается до первого кадра: пустой DockingManager уже отрисован,
            // а тяжёлые панели и раскладка добавляются следующим циклом диспетчера.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(AttachPreparedLayout));
        }

        /// <summary>
        /// Поднимает подготовленную раскладку в DockingManager после первого кадра и запускает
        /// пересборку палитры «Активности» (она тоже асинхронна).
        /// </summary>
        private void AttachPreparedLayout()
        {
            if (_preparedLayoutRoot != null)
            {
                dockManager.Layout = _preparedLayoutRoot;
                _preparedLayoutRoot = null;
            }

            InitializeLayoutAutoSave();
            StartupTimer.Mark("MainView: раскладка поднята после первого кадра");

            RefreshActivityPalette();
        }


        private List<LayoutDocumentPane> FindAllDocumentPanes(LayoutRoot layoutRoot)
        {
            List<LayoutDocumentPane> result = new List<LayoutDocumentPane>();

            void SearchDocumentPanes(ILayoutElement element)
            {
                if (element is LayoutDocumentPane documentPane)
                {
                    result.Add(documentPane);
                }
                else if (element is ILayoutContainer container)
                {
                    foreach (ILayoutElement child in container.Children)
                    {
                        SearchDocumentPanes(child);
                    }
                }
            }

            if (layoutRoot?.RootPanel != null)
            {
                SearchDocumentPanes(layoutRoot.RootPanel);
            }

            return result;
        }

        private LayoutRoot CreateDefaultLayout()
        {
            Log.Write("Creating default layout");

            // Create LayoutRoot
            LayoutRoot layoutRoot = new LayoutRoot();

            // Create main horizontal panel
            LayoutPanel layoutPanel = new LayoutPanel { Orientation = Orientation.Horizontal };

            // Left panel - LayoutAnchorablePaneGroup
            LayoutAnchorablePaneGroup leftLayoutAnchorablePaneGroup = new LayoutAnchorablePaneGroup
            {
                Orientation = Orientation.Vertical,
                DockWidth = new GridLength(0.5, GridUnitType.Star),
                DockMinWidth = 350
            };

            LayoutAnchorablePane leftPane = new LayoutAnchorablePane();

            // Project anchorable
            LayoutAnchorable projectAnchorable = new LayoutAnchorable
            {
                ContentId = "ProjectManager",
                Title = FindResource("lang_main_project") as string,
                AutoHideMinWidth = 350,
                CanClose = false,
                CanHide = false,
                Content = wfProjectBorder
            };
            leftPane.Children.Add(projectAnchorable);

            // Activities anchorable
            LayoutAnchorable activitiesAnchorable = new LayoutAnchorable
            {
                ContentId = "Activities",
                Title = FindResource("lang_main_activities") as string,
                AutoHideMinWidth = 350,
                CanClose = false,
                CanHide = false,
                Content = WfToolboxBorder
            };
            leftPane.Children.Add(activitiesAnchorable);

            // Outline anchorable
            LayoutAnchorable outlineAnchorable = new LayoutAnchorable
            {
                ContentId = "Outline",
                Title = FindResource("lang_main_outline") as string,
                AutoHideMinWidth = 350,
                CanClose = false,
                CanHide = false,
                Content = WfOutlineViewBorder
            };
            leftPane.Children.Add(outlineAnchorable);

            leftLayoutAnchorablePaneGroup.Children.Add(leftPane);
            layoutPanel.Children.Add(leftLayoutAnchorablePaneGroup);

            // Center - LayoutDocumentPaneGroup
            LayoutDocumentPaneGroup documentPaneGroup = new LayoutDocumentPaneGroup();
            documentPaneGroup.Children.Add(docGroup);
            layoutPanel.Children.Add(documentPaneGroup);

            // Right panel - LayoutAnchorablePaneGroup
            LayoutAnchorablePaneGroup rightLayoutAnchorablePaneGroup = new LayoutAnchorablePaneGroup
            {
                Orientation = Orientation.Vertical,
                DockWidth = new GridLength(600)
            };

            // Properties pane
            LayoutAnchorablePane propertiesPane = new LayoutAnchorablePane();
            LayoutAnchorable propertiesAnchorable = new LayoutAnchorable
            {
                ContentId = "Properties",
                Title = FindResource("lang_main_activity_properties") as string,
                CanClose = false,
                CanHide = false,
                Content = WfPropertyBorder
            };
            propertiesPane.Children.Add(propertiesAnchorable);
            rightLayoutAnchorablePaneGroup.Children.Add(propertiesPane);

            // Log pane
            LayoutAnchorablePane logPane = new LayoutAnchorablePane();
            LayoutAnchorable logAnchorable = new LayoutAnchorable
            {
                ContentId = "Log",
                Title = FindResource("lang_main_log") as string,
                CanClose = false,
                CanHide = false,
                Content = LogViewerControl
            };
            logPane.Children.Add(logAnchorable);
            rightLayoutAnchorablePaneGroup.Children.Add(logPane);

            // Locals pane
            LayoutAnchorablePane localsPane = new LayoutAnchorablePane();
            LayoutAnchorable localsAnchorable = new LayoutAnchorable
            {
                ContentId = "Locals",
                Title = FindResource("lang_main_locals") as string,
                CanClose = false,
                CanHide = false,
                Content = localsBorder
            };
            localsPane.Children.Add(localsAnchorable);
            rightLayoutAnchorablePaneGroup.Children.Add(localsPane);


            // Chat pane
            LayoutAnchorablePane chatPane = new LayoutAnchorablePane();
            LayoutAnchorable chatAnchorable = new LayoutAnchorable
            {
                ContentId = "Chat",
                Title = "Chat",
                CanClose = false,
                CanHide = false,
                Content = chatPanel
            };
            chatPane.Children.Add(chatAnchorable);
            rightLayoutAnchorablePaneGroup.Children.Add(chatPane);

            layoutPanel.Children.Add(rightLayoutAnchorablePaneGroup);

            // Set the layout
            layoutRoot.RootPanel = layoutPanel;
            Log.Write("Default layout created successfully");

            return layoutRoot;
        }

        public bool? ShowDialogMessage(string message)
        {
            ErrorDialog.Show(message, this);
            return null;
        }

        public void NotifyMessage(Notify notify) { }

        private void OnDesignerErrorCaptured(object sender, RPA.Core.DesignerErrorSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnDesignerErrorCaptured(sender, snapshot)));
                return;
            }

            docGroupHelper?.ShowDesignerError(snapshot.FilePath, snapshot);
        }

        private async void OnDesignerErrorSendRequested(object sender, RPA.Core.DesignerErrorSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            string prompt = snapshot.BuildPromptText();
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            ActivateChatPanel();
            await chatPanel.SendPromptAsync(prompt);
        }

        private void ActivateChatPanel()
        {
            var anchorable = dockManager?.Layout?
                .Descendents()
                .OfType<LayoutAnchorable>()
                .FirstOrDefault(a => string.Equals(a.ContentId, "Chat", StringComparison.Ordinal));

            if (anchorable != null)
            {
                anchorable.IsActive = true;
                anchorable.Show();
            }
        }

        private void ShowLocalsPanel()
        {
            var anchorable = dockManager?.Layout?
                .Descendents()
                .OfType<LayoutAnchorable>()
                .FirstOrDefault(a => string.Equals(a.ContentId, "Locals", StringComparison.Ordinal));

            if (anchorable != null)
            {
                anchorable.IsActive = true;
                anchorable.Show();
            }
            else
            {
                if (dockManager?.Layout == null)
                {
                    return;
                }

                // Панель отсутствует в текущей раскладке (например, сохранённая до появления Locals
                // раскладка ADLayout не содержит anchorable «Locals»). Создаём её заново и докаем
                // в правую группу, как в дефолтной раскладке.
                anchorable = new LayoutAnchorable
                {
                    ContentId = "Locals",
                    Title = FindResource("lang_main_locals") as string,
                    CanClose = false,
                    CanHide = false,
                    Content = localsBorder
                };
                anchorable.AddToLayout(dockManager, AnchorableShowStrategy.Right);
                anchorable.IsActive = true;
                anchorable.Show();
            }
        }

        private void LocalsPanelMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ShowLocalsPanel();
        }


        private void NuGetPanelMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ShowNuGetPanel();
        }

        private void RecentProjectMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem item && item.DataContext is RecentProjectEntry entry && DataContext is MainViewModel viewModel)
            {
                viewModel.OpenRecentProject(entry.Path);
            }
        }

        private void CheckActivityCompatibilityMenuItem_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = LocalizeHelper.Get("lang_main_check_activity_compat"),
                Filter = "C# project (*.csproj)|*.csproj|All files (*.*)|*.*",
                CheckFileExists = true
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                ActivityCompatibilityReport report = new ActivityCompatibilityChecker().Check(dialog.FileName);
                ProjectCompatibilityView view = new ProjectCompatibilityView();
                view.SetReport(report);

                Window owner = Application.Current?.MainWindow;
                if (owner != null && owner.IsLoaded && owner.IsVisible)
                {
                    view.Owner = owner;
                    view.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                }

                _ = view.ShowDialog();
            }
            catch (Exception ex)
            {
                ErrorDialog.ShowException(ex, "Проверка совместимости проекта", this);
            }
        }

        /// <summary>Сброс всех кэшей оптимизаций (палитра, NuGet-индекс и мемоизация) из меню «Настройки».</summary>
        private void ResetCachesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            RPA.Core.Services.StudioCacheReset.ResetAll();
            nuGetPanel?.ViewModel?.ResetCaches();
            RefreshActivityPalette();
        }

        /// <summary>Пункт «Настройки → Стартовый скрипт…»: тематизированный диалог ввода имени файла.</summary>
        private void StartScriptMenuItem_Click(object sender, RoutedEventArgs e)
        {
            StartScriptView view = new StartScriptView
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            _ = view.ShowDialog();
        }

        /// <summary>Пункт «Настройки → Локальные переменные…»: диалог выбора источника данных панели Locals.</summary>
        private void LocalsProviderModeMenuItem_Click(object sender, RoutedEventArgs e)
        {
            LocalsProviderModeView view = new LocalsProviderModeView
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            _ = view.ShowDialog();
        }
        /// <summary>Пункт «Настройки → Встроенные активности…»: диалог управления загрузкой встроенных библиотек.</summary>
        private void BuiltinActivitiesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            BuiltinActivitiesView view = new BuiltinActivitiesView
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            bool? accepted = view.ShowDialog();
            if (accepted != true)
            {
                return;
            }

            // Состав палитры и правила подмены Activities.* зависят от настройки: сбрасываем кэши,
            // пересобираем палитру/каталог и пересканируем пакеты, чтобы внешние Activities.*
            // подхватились (или вернулись встроенные) без перезапуска студии.
            RPA.Core.Services.StudioCacheReset.ResetAll();
            RefreshActivityPalette();
            ScanNuGetActivities(nuGetPanel?.ViewModel?.ProjectPath);
        }


        private void ShowNuGetPanel()
        {
            if (nuGetPanel == null)
            {
                return;
            }

            // Панель открывается вкладкой в панели документов: там широкая область, в которой
            // двухколоночный макет менеджера пакетов читается. Если пользователь утащил вкладку
            // в боковой док, второй экземпляр не создаётся — находится по ContentId.
            LayoutContent opened = FindNuGetContent();
            if (opened != null)
            {
                if (!ReferenceEquals(opened.Content, nuGetPanel))
                {
                    opened.Content = nuGetPanel;
                }

                opened.IsSelected = true;
                opened.IsActive = true;
                nuGetContent = opened;
                return;
            }

            LayoutDocument document = FindNuGetDocument();
            if (document == null)
            {
                document = new LayoutDocument
                {
                    ContentId = NuGetContentId,
                    Title = "NuGet",
                    Content = nuGetPanel
                };
                document.Closed += NuGetDocument_Closed;
                docGroup.Children.Add(document);
            }
            else
            {
                document.Content = nuGetPanel;
            }

            document.IsSelected = true;
            document.IsActive = true;
            nuGetContent = document;
        }

        /// <summary>Вкладка NuGet, если она уже открыта (содержимое панели при этом переиспользуется).</summary>
        private LayoutDocument FindNuGetDocument()
        {
            if (nuGetContent is LayoutDocument current && docGroup.Children.Contains(current))
            {
                return current;
            }

            LayoutDocument existing = docGroup.Children
                .OfType<LayoutDocument>()
                .FirstOrDefault(document => document.ContentId == NuGetContentId);

            if (existing != null)
            {
                existing.Closed -= NuGetDocument_Closed;
                existing.Closed += NuGetDocument_Closed;
            }

            return existing;
        }

        /// <summary>Открытая панель NuGet в любом месте раскладки — вкладка документа или боковой док.</summary>
        private LayoutContent FindNuGetContent()
        {
            return dockManager.Layout?.Descendents()
                .OfType<LayoutContent>()
                .FirstOrDefault(content => content.ContentId == NuGetContentId);
        }

        private void NuGetDocument_Closed(object sender, EventArgs e)
        {
            if (sender is LayoutDocument document)
            {
                document.Closed -= NuGetDocument_Closed;
            }

            if (ReferenceEquals(nuGetContent, sender))
            {
                nuGetContent = null;
            }
        }


        /// <summary>
        /// Показывает панель NuGet для указанного проекта (пункт «Добавить зависимость»).
        /// В параметре может прийти папка или файл проекта (.csproj) — панель принимает папку.
        /// </summary>
        public void ShowNuGetPanelFor(string projectPath)
        {
            string projectFolder = ProjectPathResolver.GetProjectFolder(projectPath);
            if (nuGetPanel != null && !string.IsNullOrWhiteSpace(projectFolder))
            {
                _ = nuGetPanel.SetProjectFolder(projectFolder);
            }

            ShowNuGetPanel();
        }

        private void RemoveDesigner(string loadedFile)
        {
            ((BaseViewModel)DataContext).Cmd.Execute(new List<object> { "CmdRemoveDesigner", loadedFile });
        }

        private void SetActiveDesigner(string loadedFile)
        {
            ((BaseViewModel)DataContext).Cmd.Execute(new List<object> { "CmdSetActiveDesigner", loadedFile });
        }

        private void MainView_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyMaximizeMargin();
            ApplyMainMenuTheme();
            // Создаём панели и готовим раскладку ДО создания DocGroupHelper: он фиксирует ссылку на
            // docGroup, а docGroup окончательно определяется при десериализации/построении раскладки.
            EnsureShellInitialized();


            // Панель документов: закрытие вкладки активирует соседнюю (дизайнер или редактор кода).
            tabsCloseCoordinator = new DocumentTabsCloseCoordinator(docGroup);

            docGroupHelper = new DocGroupHelper(docGroup, RemoveDesigner, SyncWFControls, (MainViewModel)DataContext, SetActiveDesigner, NotifyActiveDocumentChanged, TakeReplaceableCodeTab);
            WorkflowDesigners.CollectionChanged += docGroupHelper.WorkflowDesigners_CollectionChanged;
            // Подписка идёт после DocGroupHelper: соседняя вкладка активируется уже после того,
            // как модель дизайнеров убрала документ и выбрала вкладку по-своему.
            WorkflowDesigners.CollectionChanged += WorkflowDesigners_CollectionChanged_ActivateNeighbour;
            ((MainViewModel)DataContext).OpenCodeDocuments.CollectionChanged += OpenCodeDocuments_CollectionChanged;
        }

        /// <summary>
        /// Вкладку дизайнера закрыли: модель уже убрала документ (и могла выбрать вкладку по-своему) —
        /// активируем соседнюю вкладку по фактическому порядку панели документов.
        /// </summary>
        private void WorkflowDesigners_CollectionChanged_ActivateNeighbour(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Remove
                || e.Action == NotifyCollectionChangedAction.Reset)
            {
                _ = tabsCloseCoordinator?.ApplyPendingActivation();
            }
        }

        /// <summary>
        /// Путь активной вкладки панели документов (дизайнер или редактор кода/XAML) — то, что видит
        /// пользователь. По нему <c>Main.SaveSessionState</c> запоминает активную вкладку сессии.
        /// </summary>
        internal string GetActiveDocumentPath()
        {
            if (docGroup == null)
            {
                return null;
            }

            return DocumentTabsCloseCoordinator.PathOf(
                DocumentTabsCloseCoordinator.FindActive(docGroup.Children.OfType<LayoutDocument>()));
        }

        /// <summary>
        /// Явное закрытие <b>всех</b> вкладок панели документов — шаг закрытия проекта
        /// (<c>Main.CloseProjectCore</c>). Раньше вкладки «закрывались» как побочный эффект реакции
        /// моделей на очистку коллекций (<c>OpenCodeDocuments.Clear()</c>, <c>WorkflowDesigners.Clear()</c>
        /// → <c>DocGroupHelper</c> делал <c>docGroup.Children.Clear()</c>): вкладки редактора кода/XAML
        /// закрывались только по совпадению типа содержимого, панель NuGet, безымянные вкладки и
        /// откреплённые окна оставались, а bulk-очистка не снимала вкладки штатным путём.
        /// <para>
        /// Здесь вкладки закрываются по одной (<see cref="LayoutDocument.Close()"/>), предварительно
        /// отписываясь от обработчиков студии: закрытие проекта — это выгрузка, а не «пользователь закрыл
        /// вкладку», поэтому модель не должна получать <c>Closed</c> и стэшить буферы документов.
        /// </para>
        /// </summary>
        internal void CloseAllDocumentTabs()
        {
            tabsCloseCoordinator?.Reset();

            List<LayoutDocument> paneDocuments = docGroup?.Children.OfType<LayoutDocument>().ToList()
                                                 ?? new List<LayoutDocument>();

            // Вкладки вне панели документов (откреплённые окна) координатор не видит — закрываем их сами.
            List<LayoutDocument> layoutDocuments = dockManager?.Layout?.Descendents()
                                                       .OfType<LayoutDocument>()
                                                       .ToList()
                                                   ?? new List<LayoutDocument>();

            foreach (LayoutDocument document in layoutDocuments.Where(d => !paneDocuments.Contains(d)).ToList())
            {
                DetachStudioTabHandlers(document);
                document.Close();
            }

            IReadOnlyList<LayoutDocument> remaining = tabsCloseCoordinator != null
                ? tabsCloseCoordinator.CloseAll(DetachStudioTabHandlers)
                : ClosePaneDocumentsWithoutCoordinator(paneDocuments);

            foreach (LayoutDocument document in remaining)
            {
                Log.Write($"WARNING: вкладка {document?.Title} не закрылась при закрытии проекта — снимаем из панели документов принудительно.");
                document?.Close();
                (document?.Parent as ILayoutContainer)?.RemoveChild(document);
            }

            // Состояние вкладок, привязанное к проекту (баннеры и ожидающие ошибки загрузки),
            // уезжает вместе с проектом.
            docGroupHelper?.ClearProjectState();

            int left = docGroup?.Children.OfType<LayoutDocument>().Count() ?? 0;
            if (left > 0)
            {
                Log.Write($"WARNING: после закрытия проекта в панели документов осталось вкладок: {left}.");
            }
        }

        /// <summary>Закрытие вкладок панели, когда координатор ещё не создан (окно не загружено).</summary>
        private static IReadOnlyList<LayoutDocument> ClosePaneDocumentsWithoutCoordinator(IEnumerable<LayoutDocument> documents)
        {
            List<LayoutDocument> remaining = new List<LayoutDocument>();
            foreach (LayoutDocument document in documents.ToList())
            {
                document.Close();
                if (document.Parent != null)
                {
                    remaining.Add(document);
                }
            }

            return remaining;
        }

        /// <summary>
        /// Снимает студийные обработчики вкладки перед её закрытием при закрытии проекта: иначе
        /// <c>Closed</c> уходит в модель (<c>CmdRemoveDesigner</c>/<c>CmdCloseCodeDocument</c>) и
        /// стэшит буфер только что выгруженного документа.
        /// </summary>
        private void DetachStudioTabHandlers(LayoutDocument document)
        {
            if (document == null)
            {
                return;
            }

            if (DocumentTabsCloseCoordinator.IsCodeTab(document))
            {
                DetachCodeTabHandlers(document);
                return;
            }

            if (document.ContentId == NuGetContentId)
            {
                document.Closed -= NuGetDocument_Closed;
                if (ReferenceEquals(nuGetContent, document))
                {
                    nuGetContent = null;
                }

                return;
            }

            docGroupHelper?.DetachDesignerTabHandlers(document);
        }

        private void OpenCodeDocuments_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Add)
            {
                foreach (CodeDocument document in e.NewItems)
                {
                    AddCodeDocumentTab(document);
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Remove)
            {
                foreach (CodeDocument document in e.OldItems)
                {
                    CloseCodeDocumentTab(document.FilePath);
                }
            }
            else if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (LayoutDocument document in docGroup.Children.OfType<LayoutDocument>()
                    .Where(d => d.Content is CodeEditorView).ToList())
                {
                    document.Close();
                }
            }
        }

        private void AddCodeDocumentTab(CodeDocument document)
        {
            OpenDocumentTimer.Mark("MainView.AddCodeDocumentTab: начало");
            CodeEditorView view = new CodeEditorView();
            OpenDocumentTimer.Mark("MainView.AddCodeDocumentTab: new CodeEditorView");
            view.LoadDocument(document);
            OpenDocumentTimer.Mark("MainView.AddCodeDocumentTab: LoadDocument + ApplyLanguage + RefreshFoldings");

            bool replaceDesigner = !string.IsNullOrEmpty(_codeReplacesDesignerPath)
                && string.Equals(_codeReplacesDesignerPath, document.FilePath, StringComparison.OrdinalIgnoreCase);

            LayoutDocument layoutDocument = replaceDesigner ? FindDesignerTab(document.FilePath) : null;

            if (layoutDocument != null)
            {
                // Дизайнер убираем из вкладки: тот же LayoutDocument теперь показывает редактор кода.
                docGroupHelper?.DetachDesignerTabHandlers(layoutDocument);
                layoutDocument.Content = view;
                layoutDocument.ContentId = "code:" + document.FilePath;
                _codeReplacesDesignerPath = null;
            }
            else
            {
                layoutDocument = new LayoutDocument
                {
                    Content = view,
                    ContentId = "code:" + document.FilePath,
                    Title = document.Title
                };
                docGroup.Children.Add(layoutDocument);
            }

            MultiBinding titleBinding = new MultiBinding
            {
                Converter = new DocumentTitleConverter()
            };
            titleBinding.Bindings.Add(new Binding { Source = document.Title });
            titleBinding.Bindings.Add(new Binding("IsDirty") { Source = document });
            _ = BindingOperations.SetBinding(layoutDocument, LayoutContent.TitleProperty, titleBinding);

            layoutDocument.Closed += CodeTab_Closed;

            // Активная вкладка кода/XAML тоже пересчитывает «Сохранить» (CanSave у активного кода).
            layoutDocument.IsSelectedChanged += CodeTab_IsSelectedChanged;

            layoutDocument.IsSelected = true;
            layoutDocument.IsActive = true;
            OpenDocumentTimer.Mark("MainView.AddCodeDocumentTab: вкладка добавлена");

            // Первый рендер (текст виден): Loaded срабатывает после включения в визуальное дерево
            // и первого layout - это момент появления текста в метрике клик -> текст.
            RoutedEventHandler firstLoaded = null;
            firstLoaded = (s, e) =>
            {
                view.Loaded -= firstLoaded;
                OpenDocumentTimer.Mark("MainView.AddCodeDocumentTab: первый рендер (текст виден)");
            };
            view.Loaded += firstLoaded;
        }
        private void CloseCodeDocumentTab(string filePath)
        {
            LayoutDocument document = docGroup.Children.OfType<LayoutDocument>()
                .FirstOrDefault(d => d.ContentId == "code:" + filePath);
            document?.Close();
        }

        private void CodeTab_Closed(object sender, EventArgs e)
        {
            if (sender is LayoutDocument document && DocumentTabsCloseCoordinator.IsCodeTab(document))
            {
                string path = DocumentTabsCloseCoordinator.PathOf(document);
                if (!string.IsNullOrEmpty(path))
                {
                    ((BaseViewModel)DataContext)?.Cmd.Execute(new List<object> { "CmdCloseCodeDocument", path });
                }
            }
        }

        private void CodeTab_IsSelectedChanged(object sender, EventArgs e)
        {
            if (sender is LayoutDocument document && document.IsSelected)
            {
                NotifyActiveDocumentChanged();
            }
        }

        /// <summary>
        /// Отписывает вкладку редактора кода от её обработчиков (и редактор — от документа).
        /// Нужно перед заменой «код → дизайнер», чтобы обработчики не накапливались при
        /// многократном переключении вида.
        /// </summary>
        internal void DetachCodeTabHandlers(LayoutDocument document)
        {
            if (document == null)
            {
                return;
            }

            document.Closed -= CodeTab_Closed;
            document.IsSelectedChanged -= CodeTab_IsSelectedChanged;

            if (document.Content is CodeEditorView codeView)
            {
                codeView.DetachDocument();
            }
        }

        /// <summary>
        /// Забирает вкладку редактора кода, помеченную для замены дизайнером, снимая её код-обработчики.
        /// Возвращает <c>null</c>, если замена не ожидается или вкладка не найдена.
        /// </summary>
        internal LayoutDocument TakeReplaceableCodeTab(string filePath)
        {
            if (string.IsNullOrEmpty(_designerReplacesCodePath)
                || !string.Equals(_designerReplacesCodePath, filePath, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            _designerReplacesCodePath = null;
            LayoutDocument document = FindCodeTab(filePath);
            if (document != null)
            {
                DetachCodeTabHandlers(document);
            }

            return document;
        }

        /// <summary>
        /// Помечает, что следующая вкладка дизайнера (<see cref="DocGroupHelper.AddDocument"/>) должна
        /// заменить вкладку редактора кода тем же файлом, а не создавать новую.
        /// </summary>
        internal void BeginReplaceCodeTab(string filePath)
        {
            _designerReplacesCodePath = filePath;
        }

        /// <summary>Отменяет ожидающую замену вкладки кода на дизайнер (ошибка открытия).</summary>
        internal void CancelReplaceCodeTab()
        {
            _designerReplacesCodePath = null;
        }

        /// <summary>Вкладка редактора кода по пути файла (признак — <c>ContentId = code:…</c>), или <c>null</c>.</summary>
        private LayoutDocument FindCodeTab(string filePath)
        {
            return docGroup.Children.OfType<LayoutDocument>()
                .FirstOrDefault(d => DocumentTabsCloseCoordinator.IsCodeTab(d)
                    && string.Equals(DocumentTabsCloseCoordinator.PathOf(d), filePath, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Помечает, что следующая вкладка редактора кода (<see cref="AddCodeDocumentTab"/>) должна
        /// заменить вкладку дизайнера тем же файлом, а не создавать новую.
        /// </summary>
        internal void BeginReplaceDesignerTab(string filePath)
        {
            _codeReplacesDesignerPath = filePath;
        }

        /// <summary>Вкладка дизайнера по пути файла (признак — <c>Tag</c> поверхности), или <c>null</c>.</summary>
        private LayoutDocument FindDesignerTab(string filePath)
        {
            return docGroup.Children.OfType<LayoutDocument>()
                .FirstOrDefault(d => d.Content is FrameworkElement view
                    && view.Tag is string tag
                    && string.Equals(tag, filePath, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Оповещает модель о смене активной вкладки (для пересчёта «Сохранить»).</summary>
        private void NotifyActiveDocumentChanged()
        {
            ((BaseViewModel)DataContext)?.Cmd.Execute("CmdActiveDocumentChanged");
        }

        public void ActivateCodeDocument(string filePath)
        {
            LayoutDocument document = docGroup.Children.OfType<LayoutDocument>()
                .FirstOrDefault(d => d.ContentId == "code:" + filePath);
            if (document != null)
            {
                document.IsActive = true;
                document.IsSelected = true;
            }
        }

        private void InitializeLayoutAutoSave()
        {
            // Initialize debounce timer for auto-saving layout
            _layoutSaveTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            _layoutSaveTimer.Tick += LayoutSaveTimer_Tick;

            // Subscribe to layout change events
            dockManager.LayoutChanged += DockManager_LayoutChanged;
        }

        private void DockManager_LayoutChanged(object sender, EventArgs e)
        {
            // Откреплённая панель получает собственную копию темы Metro, где вкладки объявлены
            // светлыми — переносим на неё (и на сам DockingManager) текущую палитру.
            Services.AppSettings.ReapplyDockManagerResources();

            // Reset and restart timer on each layout change (debounce pattern)
            _layoutSaveTimer.Stop();
            _layoutSaveTimer.Start();
        }

        private void LayoutSaveTimer_Tick(object sender, EventArgs e)
        {
            // Timer elapsed - user stopped making changes for 2 seconds
            _layoutSaveTimer.Stop();
            SaveWorkspaceLayout();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if ((DataContext as MainViewModel)?.Model is RPA.Models.Main mainModel)
            {
                if (!mainModel.ConfirmSaveOrDiscardChanges())
                {
                    e.Cancel = true;
                    return;
                }

                mainModel.SaveSessionState();
            }

            // При закрытии студии останавливаем запущенный WF-процесс: иначе фоновый
            // WorkflowApplication продолжает отладку и удерживает процесс в памяти после
            // закрытия окна. Остановка идёт после подтверждения закрытия (при отмене прогон
            // остаётся живым) и до финального сохранения раскладки.
            StopRunningWorkflowOnClose();



            // Save layout one final time before closing
            if (_layoutSaveTimer != null)
            {
                _layoutSaveTimer.Stop();
                SaveWorkspaceLayout();
            }

            // Cleanup
            if (_layoutSaveTimer != null)
            {
                _layoutSaveTimer.Tick -= LayoutSaveTimer_Tick;
                _layoutSaveTimer = null;
            }

            if (dockManager != null)
            {
                dockManager.LayoutChanged -= DockManager_LayoutChanged;
            }

            base.OnClosing(e);
        }

        /// <summary>
        /// Останавливает запущенный WF-процесс при закрытии главного окна.
        /// Без этого фоновый <c>WorkflowApplication</c> (в т.ч. остановленный на точке останова)
        /// продолжает жить после закрытия окна, и процесс студии не завершается.
        /// </summary>
        private void StopRunningWorkflowOnClose()
        {
            try
            {
                CustomWfDesigner designer = CustomWfDesigner.GetInstance();
                CustomWfDesignerState state = designer?.CustomWfDesignerState ?? CustomWfDesignerState.Stop;

                RPA.Logging.Log.Write($"OnClosing: состояние WF-дизайнера перед закрытием окна = {state}.");

                if (state == CustomWfDesignerState.Stop)
                {
                    return;
                }

                RPA.Logging.Log.Write("OnClosing: запущен WF-процесс — вызываю CustomWfDesigner.WorkflowStop().");
                designer.WorkflowStop();
            }
            catch (Exception ex)
            {
                RPA.Logging.Log.Write("OnClosing: не удалось остановить WF-процесс.", ex);
            }
        }


        private void SyncWFControls(WorkflowDesigner workflowDesigner)
        {
            WfPropertyBorder.Child = workflowDesigner?.PropertyInspectorView;
            WfOutlineViewBorder.Child = workflowDesigner?.OutlineView;
            WfVisualTreeThemer.ApplyWhenLoaded(workflowDesigner?.OutlineView as FrameworkElement);

            if (WfPropertyBorder.Child is UIElement propertyInspector)
            {
                _propertyStyleHelper.SetPropertyStyles(propertyInspector);
            }
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            DesignerView designerView = ((MainViewModel)DataContext).ActiveWorkflowDesigner.Context.Services.GetService<DesignerView>();

            designerView.WorkflowShellBarItemVisibility =
                ShellBarItemVisibility.Imports |
                ShellBarItemVisibility.MiniMap |
                ShellBarItemVisibility.Variables |
                ShellBarItemVisibility.Arguments |
                ShellBarItemVisibility.Zoom |
                ShellBarItemVisibility.PanMode;
        }

        private void ListView_SourceUpdated(object sender, DataTransferEventArgs e)
        {
            ListView listView = sender as ListView;
            if (listView.Items.Count > 0)
            {
                object item = listView.Items[listView.Items.Count - 1];
                listView.ScrollIntoView(item);
            }

        }

        private void SaveWorkspaceLayoutToStringCommand_Click(object sender, RoutedEventArgs e)
        {
            SaveWorkspaceLayout();
        }

        private void SaveWorkspaceLayout()
        {
            try
            {
                if (_resetLayout)
                {
                    return;
                }

                XmlLayoutSerializer layoutSerializer = new XmlLayoutSerializer(dockManager);

                using StringWriter stringWriter = new StringWriter();
                layoutSerializer.Serialize(stringWriter);
                string layoutXml = stringWriter.ToString();
                Properties.Settings.Default.ADLayout = layoutXml;
                Properties.Settings.Default.Save();
            }
            catch (Exception ex)
            {
                ErrorDialog.ShowException(ex, "Failed to save workspace layout", this);
            }
        }

        private void RestWorkspaceLayout_Click(object sender, RoutedEventArgs e)
        {
            Properties.Settings.Default.ADLayout = null;
            Properties.Settings.Default.Save();
            _resetLayout = true;
            _ = MessageBox.Show("Please reboot application for skip layout settings");
        }
    }
}
