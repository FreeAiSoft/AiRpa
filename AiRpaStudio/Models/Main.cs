using System;
using System.Activities.Core.Presentation;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Threading.Tasks;
using Agent.Mvvm;
using RPA.Core;
using RPA.Core.Generation;
using RPA.Entities;
using RPA.Enums;
using RPA.Helpers;
using RPA.Logging;
using RPA.ViewModels;
using RPA.Views;
using RPA.VsProject;
using Agent.Core.Services;
using RPA.Shared.Services;
using RpaCommon;

namespace RPA.Models
{
    public class Main : BaseModel
    {
        #region MVVM

        #region Fields

        private string language;

        /// <summary>
        /// Идёт восстановление сессии: изменения набора вкладок в этот момент не сохраняем, иначе
        /// промежуточное состояние (открыта только главная активность) затрёт сохранённый список.
        /// </summary>
        private bool _isRestoringSession;

        /// <summary>
        /// Идёт закрытие проекта: изменения набора вкладок в этот момент не сохраняем, иначе
        /// очистка вкладок затёрла бы уже сохранённую сессию текущего проекта.
        /// </summary>
        private bool _isClosingProject;

        #endregion Fields

        public Main()
        {
            // Состояние вкладок сохраняется в одном месте и для обоих режимов проекта: классический
            // project.json (CustomWfDesigner.LoadProject) и проект Visual Studio (.sln/.csproj).
            CustomWfDesigner.WorkflowDesigners.CollectionChanged += WorkflowTabs_CollectionChanged;
            OpenCodeDocuments.CollectionChanged += WorkflowTabs_CollectionChanged;
            // Кнопки «Сохранить»/«Сохранить всё» учитывают и дизайнеры, и редакторы кода/XAML.
            CustomWfDesigner.PropertyChanged += (s, e) => NotifySaveStateChanged();
            OpenCodeDocuments.CollectionChanged += OpenCodeDocuments_CollectionChanged_ForSave;

            // При удалении файла через дерево проекта закрываем его вкладку встроенного редактора кода/XAML.
            ProjectManager.FileDeleting -= CmdDiscardCodeDocument;
            ProjectManager.FileDeleting += CmdDiscardCodeDocument;

            RefreshRecentProjects();
        }

        private void WorkflowTabs_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            SaveSessionState();
        }

        #region Properties
        public CustomWfDesigner CustomWfDesigner { get; } = CustomWfDesigner.GetInstance();

        public ProjectManager ProjectManager { get; set; } = ProjectManager.GetInstance();

        public ObservableCollection<CodeDocument> OpenCodeDocuments { get; } = new ObservableCollection<CodeDocument>();

        /// <summary>Недавно открывавшиеся проекты (имя + полный путь), показываются в меню «Файл».</summary>
        public ObservableCollection<RecentProjectEntry> RecentProjects { get; } = new ObservableCollection<RecentProjectEntry>();

        public string Language
        {
            get => language;
            set
            {
                language = value;
                CultureInfo culture = value == "RU" ? CultureInfo.GetCultureInfo("ru-RU") : CultureInfo.GetCultureInfo("en-US");
                App.Language = culture;
                Properties.Settings.Default.Language = value;
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

        #endregion Properties

        #endregion MVVM

        public override void Run()
        {
            StartupTimer.Mark("Main.Run: начало");
            // Регистрация метаданных дизайнера (вьюхи стандартных активностей WF) запускается в фоне, чтобы не блокировать UI-поток; завершение гарантируется в WfDesignerEnvironment.Configure.
            WfDesignerEnvironment.StartDesignerMetadataRegistration();
            StartupTimer.Mark("Main.Run: DesignerMetadata().Register() (запущено в фоне)");
            SetLanguage();
            StartupTimer.Mark("Main.Run: SetLanguage()");
            _ = AppSettings.GetInstance();
            StartupTimer.Mark("Main.Run: AppSettings.GetInstance()");
        }

        private void SetLanguage()
        {
            string lang = Properties.Settings.Default.Language;

            if (string.IsNullOrEmpty(lang))
            {
                //  автоматическая установка языка по культуре
                CultureInfo ci = CultureInfo.CurrentCulture;
                Language = ci.Name == "ru-RU" ? "RU" : "EN";
            }
            else
            {
                Language = lang;
            }
        }

        public override void Loaded()
        {
            StartupTimer.Mark("Main.Loaded: начало");
            string lastProjectPath = Properties.Settings.Default.LastLoadedProjectPath;

            if (string.IsNullOrWhiteSpace(lastProjectPath))
            {
                CreateHelloWorldProject();
                StartupTimer.Mark("Main.Loaded: CreateHelloWorldProject()");
                lastProjectPath = Properties.Settings.Default.LastLoadedProjectPath;
            }

            if (string.IsNullOrWhiteSpace(lastProjectPath))
            {
                return;
            }

            _ = LoadProjectIntoStudioAsync(lastProjectPath);
            StartupTimer.Mark("Main.Loaded: LoadProjectIntoStudio() запланирован");

        }
        /// <summary>
        /// Этап 4 (Performance_Fix_Plan.md): асинхронная загрузка проекта/сессии после показа
        /// главного окна. IO и парсинг дерева выполняются в фоне через единый ProjectLoader
        /// (ProjectManager.BuildTree), а создание/привязка дизайнеров и восстановление вкладок
        /// возвращаются на UI-поток через Dispatcher.
        /// </summary>
        private async Task LoadProjectIntoStudioAsync(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            StartupTimer.Mark("LoadProjectIntoStudioAsync: начало (этап 4)");

            bool exists = Directory.Exists(path) || File.Exists(path);
            if (!exists)
            {
                await OnUiThreadAsync(() => ClearInvalidLastProjectPath(path));
                return;
            }

            ProjectTreeBuildResult tree;
            try
            {
                tree = await Task.Run(() => ProjectManager.BuildTree(path)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await OnUiThreadAsync(() =>
                {
                    CustomWfDesigner.Log(LocalizeHelper.Get("lang_msg_vs_project_load_error", ErrorText.Of(ex)), (int)RpaCommon.Enums.LogLevel.Error);
                    ShowDialogMessage(LocalizeHelper.Get("lang_msg_vs_project_load_error", ErrorText.Of(ex)));
                });
                return;
            }

            await OnUiThreadAsync(() => LoadProjectCore(path, tree));
        }

        /// <summary>
        /// Единое применение загруженного дерева: native (project.json) и VS (.sln/.csproj) идут одним
        /// путём — применяем дерево, открываем MainActivity через единый <see cref="Project"/> и
        /// восстанавливаем вкладки сессии.
        /// </summary>
        private void LoadProjectCore(string path, ProjectTreeBuildResult tree)
        {
            try
            {
                StartupTimer.Mark("LoadProject: ProjectManager.ApplyTree() применено");
                if (!tree.Success)
                {
                    ShowDialogMessage(tree.Error.Message);
                    ClearInvalidLastProjectPath(path);
                    return;
                }

                ProjectManager.ApplyTree(tree);

                // Suppress session persistence until the tab set is restored:
                // CustomWfDesigner.LoadProject below calls WorkflowDesigners.Clear() and opens
                // MainActivity, and each change raises SaveSessionState. Enabling the flag first
                // keeps an empty/single-tab intermediate state from overwriting the saved tabs.
                _isRestoringSession = true;
                try
                {
                    // Единый объект проекта попадает в дизайнер и в VS-режиме (раньше тут был пустой Project).
                    CustomWfDesigner.LoadProject(tree.Root?.Project);

                    Properties.Settings.Default.LastLoadedProjectPath = path;
                    Properties.Settings.Default.RecentProjects =
                        RecentProjectsStore.Add(Properties.Settings.Default.RecentProjects, path);
                    Properties.Settings.Default.Save();
                    RefreshRecentProjects();

                    StartupTimer.Mark("LoadProject: RestoreSessionState()");
                    RestoreSessionState(path);
                }
                finally
                {
                    _isRestoringSession = false;
                }

                SaveSessionState();
                StartupTimer.Mark("LoadProject: SaveSessionState()");
            }
            catch (Exception ex)
            {
                CustomWfDesigner.Log(LocalizeHelper.Get("lang_msg_vs_project_load_error", ErrorText.Of(ex)), (int)RpaCommon.Enums.LogLevel.Error);
                ShowDialogMessage(LocalizeHelper.Get("lang_msg_vs_project_load_error", ErrorText.Of(ex)));
            }
        }

        /// <summary>
        /// Выполняет действие на UI-потоке через Dispatcher приложения и возвращает задачу,
        /// которую можно ожидать из фонового контекста.
        /// </summary>
        private static Task OnUiThreadAsync(Action action)
        {
            if (Application.Current?.Dispatcher == null)
            {
                action();
                return Task.CompletedTask;
            }

            return Application.Current.Dispatcher.InvokeAsync(action).Task;
        }

        /// <summary>
        /// Determines whether a stored project path points to a Visual Studio
        /// solution/project (.sln/.csproj) instead of a simple RPA project folder.
        /// </summary>
        internal static bool IsVsProjectPath(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && (path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase));
        }

        private void CreateHelloWorldProject()
        {
            ProjectCreator projectCreator = new ProjectCreator(ProjectType.Process);
            projectCreator.Project.Name = "Hello world";
            //create if not exist
            if (!Directory.Exists(Path.Combine(projectCreator.SelectedPath, projectCreator.Project.Name)))
            {
                projectCreator.CreateProject();
                Properties.Settings.Default.LastLoadedProjectPath = projectCreator.RootFolder;
                Properties.Settings.Default.Save();
            }
        }

        private void LoadProject(string path)
        {
            StartupTimer.Mark("LoadProject: начало");
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            bool exists = Directory.Exists(path) || File.Exists(path);
            if (!exists)
            {
                ClearInvalidLastProjectPath(path);
                return;
            }

            try
            {
                StartupTimer.Mark("LoadProject: ProjectManager.BuildTree()");
                ProjectTreeBuildResult tree = ProjectManager.BuildTree(path);
                LoadProjectCore(path, tree);
            }
            catch (Exception ex)
            {
                CustomWfDesigner.GetInstance().Log($"Ошибка загрузки проекта: {ex}", (int)RpaCommon.Enums.LogLevel.Error);
            }
        }

        /// <summary>
        /// Перечитывает список недавних проектов из настройки <c>RecentProjects</c>, убирает пути,
        /// которые больше не существуют, и заполняет <see cref="RecentProjects"/> для меню «Файл».
        /// </summary>
        private void RefreshRecentProjects()
        {
            string json = Properties.Settings.Default.RecentProjects;
            string cleaned = RecentProjectsStore.RemoveMissing(json);

            if (!string.Equals(json, cleaned, StringComparison.Ordinal))
            {
                Properties.Settings.Default.RecentProjects = cleaned;
                Properties.Settings.Default.Save();
            }

            RecentProjects.Clear();
            foreach (RecentProjectEntry entry in RecentProjectsStore.Parse(cleaned))
            {
                RecentProjects.Add(entry);
            }
        }

        #region Commands

        #region Files

        /// <summary>
        /// Add New Activity To Project
        /// </summary>
        public void CmdAddNewActivityToProject()
        {
            // В настройке может лежать файл проекта (.csproj/.sln) — диалогу нужна папка.
            string projectFolder = ProjectPathResolver.GetProjectFolder(Properties.Settings.Default.LastLoadedProjectPath)
                                   ?? ProjectPathResolver.GetProjectFolder(ProjectManager.ProjectFolder);
            ActivityCreator activityCreator = new ActivityCreator(projectFolder);
            MvvmFactory.CreateWindow(activityCreator, new ActivityCreatorViewModel(), new ActivityCreatorView(), ViewMode.ShowDialog);
            if (activityCreator.IsCreate)
            {
                OpenCreatedActivity(activityCreator.FilePath);
            }
        }

        /// <summary>
        /// Add New Activity To Project
        /// </summary>
        public void CmdAddNewActivityToProjectFolder(string folderPath)
        {
            // В команду может прийти путь узла дерева: для проекта Visual Studio это файл .csproj.
            ActivityCreator activityCreator = new ActivityCreator(folderPath);
            MvvmFactory.CreateWindow(activityCreator, new ActivityCreatorViewModel(), new ActivityCreatorView(), ViewMode.ShowDialog);
            if (activityCreator.IsCreate)
            {
                OpenCreatedActivity(activityCreator.FilePath);
            }
        }

        /// <summary>
        /// Добавляет произвольный файл в папку проекта (копия + узел в дереве + регистрация в .csproj).
        /// </summary>
        public void CmdAddFileToProjectFolder(string folderPath)
        {
            string sourcePath = IOHelper.GetFilePath("All files (*.*)|*.*");
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                return;
            }

            CallResult<string> result = ProjectManager.ImportFile(sourcePath, folderPath);
            if (result.Error != null)
            {
                ShowDialogMessage(result.Error.Message);
            }
        }


        /// Открывает созданную активность, добавляет узел в дерево проекта и регистрирует файл
        /// в .csproj — иначе новая активность не попадёт в сборку библиотеки Visual Studio.
        /// </summary>
        private void OpenCreatedActivity(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            // Открытие — через DesignerOpenService (единственный путь показа вкладки, этап 3 плана):
            // второй конструктор на уже открытый файл не создаётся, ошибка возвращается результатом.
            // Создание активности (AG-08) пишет .cs + дизайнер и регистрирует их в .csproj: открывать
            // дизайнер процесса для файла класса нельзя, а регистрировать файл повторно — не нужно.
            if (!filePath.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            {
                CmdOpenInCodeEditor(filePath);
                ProjectManager.AddFile(filePath);
                return;
            }
            DesignerOpenResult openResult = DesignerOpenService.ForStudio(message => CustomWfDesigner.Log(message)).OpenOrActivate(filePath);
            if (!openResult.Ok)
            {
                CustomWfDesigner.Log(openResult.Describe(), (int)RpaCommon.Enums.LogLevel.Error);
            }


            ProjectManager.AddFile(filePath);

            CallResult registerResult = ProjectManager.RegisterFileInVsProject(filePath);
            if (registerResult.Error != null)
            {
                ShowDialogMessage(registerResult.Error.Message);
            }
        }

        /// <summary>
        /// Открывает панель NuGet для указанного проекта — пункт «Добавить зависимость».
        /// </summary>
        public void CmdOpenNuGetPanel(string projectPath)
        {
            (ViewModel?.View as MainView)?.ShowNuGetPanelFor(projectPath);
        }

        public void CmdRemoveDesigner(string loadedFile)
        {
            // При закрытии проекта буфер не стэшится: правки уже сохраняются на диск или в
            // per-project буфер (<see cref="CloseProjectCore"/>), «воскрешать» их в общей коллекции нельзя.
            CustomWfDesigner.RemoveDesignerByLoadedFile(loadedFile, stashUnsaved: !_isClosingProject);
        }

        public void CmdSetActiveDesigner(string loadedFile)
        {
            _ = CustomWfDesigner.SetActiveDesigner(loadedFile);
        }

        /// <summary>
        /// Load activity or other
        /// </summary>
        /// <param name="filePath"></param>
        public void CmdTryLoadFile(string filePath)
        {
            if (filePath.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    DesignerOpenResult openResult = OpenXamlDesigner(filePath);
                    if (!openResult.Ok)
                    {
                        // Ошибка открытия — сообщение пользователю с полным текстом, а не исключение:
                        // файл может быть занят, недоступен на запись или не быть процессом вовсе.
                        string message = LocalizeHelper.Get("lang_msg_xaml_load_failed", string.Join(Environment.NewLine, openResult.Errors));
                        CustomWfDesigner.Log(message, (int)RpaCommon.Enums.LogLevel.Error);
                        ShowDialogMessage(message);
                    }
                }
                catch (Exception ex)
                {
                    CustomWfDesigner.Log(LocalizeHelper.Get("lang_msg_xaml_load_failed", ErrorText.Of(ex)), (int)RpaCommon.Enums.LogLevel.Error);
                    ShowDialogMessage(LocalizeHelper.Get("lang_msg_xaml_load_failed", ErrorText.Of(ex)));
                }
            }
            else if (filePath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
                     || filePath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                CmdVsOpenInVisualStudio(filePath);
            }
            else if (CodeLanguageProvider.GetLanguageForExtension(filePath) != null)
            {
                CmdOpenInCodeEditor(filePath);
            }
            else
            {
                try
                {
                    _ = Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    ShowDialogMessage(LocalizeHelper.Get("lang_msg_open_file_error", ErrorText.Of(ex)));
                }
            }
        }

        /// <summary>
        /// Открывает <c>.xaml</c> в дизайнере. Если файл уже открыт в редакторе кода, дизайнер
        /// грузится из буфера редактора в той же вкладке (вторая вкладка не создаётся), а после
        /// успешного открытия <see cref="CodeDocument"/> удаляется из модели. Признак «изменён»
        /// переносится из редактора в дизайнер.
        /// </summary>
        private DesignerOpenResult OpenXamlDesigner(string filePath)
        {
            MainView view = ViewModel?.View as MainView;
            CodeDocument codeDocument = OpenCodeDocuments.FirstOrDefault(
                d => string.Equals(d.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
            bool designerAlreadyOpen = CustomWfDesigner.GetDesignerByFileIgnoreCase(filePath) != null;
            bool replaceCodeTab = view != null && codeDocument != null && !designerAlreadyOpen;

            UnsavedDocumentBuffer stashed = null;
            if (!replaceCodeTab && !designerAlreadyOpen)
            {
                _ = CustomWfDesigner.UnsavedDocumentBuffers.TryGet(filePath, out stashed);
            }

            if (replaceCodeTab)
            {
                view.BeginReplaceCodeTab(filePath);
            }

            DesignerOpenResult openResult = DesignerOpenService
                .ForStudio(message => CustomWfDesigner.Log(message))
                .OpenOrActivate(filePath, replaceCodeTab ? codeDocument.Text : (stashed != null ? stashed.Text : null));

            if (openResult.Ok && !openResult.AlreadyOpen)
            {
                WorkflowDesignerEx designer = CustomWfDesigner.GetDesignerByFileIgnoreCase(filePath);

                if (replaceCodeTab)
                {
                    // Дизайнер открыт в той же вкладке, что была у редактора кода (ContentId обнулён),
                    // поэтому удаление CodeDocument из модели больше не закрывает вкладку.
                    _ = OpenCodeDocuments.Remove(codeDocument);

                    if (designer != null && codeDocument.IsDirty)
                    {
                        designer.IsEdited = true;
                    }
                }
                else if (stashed != null)
                {
                    if (designer != null)
                    {
                        designer.IsEdited = true;
                    }

                    _ = CustomWfDesigner.UnsavedDocumentBuffers.Remove(filePath);
                }
            }
            else if (replaceCodeTab)
            {
                // Ошибка открытия или вкладка дизайнера уже была открыта: код-вкладку не трогаем.
                view.CancelReplaceCodeTab();
            }

            return openResult;
        }

        /// <summary>
        /// Opens a file in the built-in code editor (XAML/C#/JSON/XML).
        /// </summary>
        public void CmdOpenInCodeEditor(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            OpenDocumentTimer.Begin("CmdOpenInCodeEditor: начало");

            if (!File.Exists(filePath))
            {
                ShowDialogMessage(LocalizeHelper.Get("lang_msg_open_file_error", "File not found"));
                return;
            }

            CodeDocument existing = OpenCodeDocuments.FirstOrDefault(
                d => string.Equals(d.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

            OpenDocumentTimer.Mark("CmdOpenInCodeEditor: поиск уже открытого код-документа");
            if (existing != null)
            {
                (ViewModel?.View as MainView)?.ActivateCodeDocument(filePath);
                return;
            }

            MainView view = ViewModel?.View as MainView;
            WorkflowDesignerEx designer = CustomWfDesigner.GetDesignerByFileIgnoreCase(filePath);

            if (designer != null)
            {
                // Файл открыт в дизайнере: сериализуем буфер и переносим его (вместе с признаком
                // «изменён») в редактор кода той же вкладки — дизайнер из вкладки убирается.
                string xamlText = null;
                try
                {
                    OpenDocumentTimer.Mark("CmdOpenInCodeEditor: designer.Flush()");
                    designer.Flush();
                    xamlText = designer.Text;
                    OpenDocumentTimer.Mark("CmdOpenInCodeEditor: designer.Text сериализован");
                }
                catch (Exception ex)
                {
                    CustomWfDesigner.Log(
                        $"Не удалось сериализовать буфер дизайнера {filePath}: {ErrorText.Of(ex)}",
                        (int)RpaCommon.Enums.LogLevel.Warn);
                }

                if (string.IsNullOrWhiteSpace(xamlText))
                {
                    // Дизайнер не загрузился (ошибка открытия) или ещё грузится: его буфер пуст.
                    // Не показываем пустой редактор — открываем исходный XAML с диска в той же вкладке,
                    // а «зомби-дизайнер», оставшийся в модели после неудачной загрузки, отсоединяем.
                    CodeDocument diskDocument = CodeDocument.Load(filePath);
                    OpenDocumentTimer.Mark("CmdOpenInCodeEditor: CodeDocument.Load (пустой буфер дизайнера)");
                    view?.BeginReplaceDesignerTab(filePath);
                    CustomWfDesigner.DetachDesignerForCodeView(filePath);
                    OpenCodeDocuments.Add(diskDocument);
                    return;
                }

                CodeDocument document = CodeDocument.FromText(filePath, xamlText, designer.IsEdited);
                OpenDocumentTimer.Mark("CmdOpenInCodeEditor: CodeDocument.FromText (буфер дизайнера)");
                view?.BeginReplaceDesignerTab(filePath);
                CustomWfDesigner.DetachDesignerForCodeView(filePath);
                OpenCodeDocuments.Add(document);
                return;
            }

            UnsavedDocumentBuffer stashed;
            if (CustomWfDesigner.UnsavedDocumentBuffers.TryGet(filePath, out stashed))
            {
                OpenCodeDocuments.Add(CodeDocument.FromText(filePath, stashed.Text, isDirty: true));
                OpenDocumentTimer.Mark("CmdOpenInCodeEditor: перенос несохранённого буфера");
                _ = CustomWfDesigner.UnsavedDocumentBuffers.Remove(filePath);
                return;
            }

            CodeDocument loaded = CodeDocument.Load(filePath);
            OpenDocumentTimer.Mark("CmdOpenInCodeEditor: CodeDocument.Load (диск) завершён");
            OpenCodeDocuments.Add(loaded);
        }

        /// <summary>
        /// Closes a code document opened in the built-in editor.
        /// </summary>
        public void CmdCloseCodeDocument(string filePath)
        {
            CodeDocument document = OpenCodeDocuments.FirstOrDefault(
                d => string.Equals(d.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

            if (document != null)
            {
                // При закрытии проекта буфер не стэшится: судьбой правок уже распорядился диалог
                // «Сохранить / Сохранить в буфер / Отмена», а закрытие проекта — это выгрузка.
                if (document.IsDirty && !_isClosingProject)
                {
                    try
                    {
                        CustomWfDesigner.UnsavedDocumentBuffers.Set(document.FilePath, document.Text, UnsavedDocumentBufferKind.Code);
                    }
                    catch (Exception ex)
                    {
                        CustomWfDesigner.Log($"Не удалось сохранить буфер {document.FilePath}: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Warn);
                    }
                }


                _ = OpenCodeDocuments.Remove(document);
            }
        }

        /// <summary>
        /// Discards a code document without stashing its buffer — used when the file is being deleted
        /// from the project tree, where "save" must not resurrect it.
        /// </summary>
        public void CmdDiscardCodeDocument(string filePath)
        {
            CodeDocument document = OpenCodeDocuments.FirstOrDefault(
                d => string.Equals(d.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

            if (document != null)
            {
                _ = OpenCodeDocuments.Remove(document);
            }

            _ = CustomWfDesigner.UnsavedDocumentBuffers.Remove(filePath);
        }


        /// <summary>
        /// Load project
        /// Хотя указываем файл, на самом деле загрузка происходит по пути к папке
        /// </summary>
        /// <param name="filePath"></param>
        public void CmdTryLoadProject()
        {
            string projFilePath = IOHelper.GetFilePath("Json files (*.json)|*.json");
            if (string.IsNullOrWhiteSpace(projFilePath))
            {
                return;
            }

            if (!CloseProject())
            {
                return;
            }

            string dirPath = Path.GetDirectoryName(projFilePath);
            LoadProject(dirPath);
        }

        /// <summary>
        /// Открывает недавно открытый проект из меню «Файл → Недавние проекты». Та же проверка
        /// несохранённых изменений, что и у остальных команд открытия проекта.
        /// </summary>
        public void CmdOpenRecentProject(string path)
        {
            if (!CloseProject())
            {
                return;
            }

            LoadProject(path);
        }

        /// <summary>
        /// Create project process type
        /// </summary>
        public void CmdWorkflowNewProcess()
        {
            ProjectCreator projectCreator = new ProjectCreator(ProjectType.Process);
            MvvmFactory.CreateWindow(projectCreator, new ProjectCreatorViewModel(), new ProjectCreatorView(), ViewMode.ShowDialog);
            if (projectCreator.IsCreate)
            {
                if (!CloseProject())
                {
                    return;
                }

                LoadProject(projectCreator.RootFolder);
            }
        }

        /// <summary>
        /// Create project library type
        /// </summary>
        public void CmdWorkflowNewLibrary()
        {
            MvvmFactory.CreateWindow(new ProjectCreator(ProjectType.Library), new ProjectCreatorViewModel(), new ProjectCreatorView(), ViewMode.ShowDialog);
        }

        /// <summary>
        /// Creates a new Workflow Designer instance and loads the Default Workflow with C# Expression Editor
        /// </summary>
        public void CmdWorkflowNewCSharp()
        {
            CustomWfDesigner.WorkflowNewCSharp();
        }

        /// <summary>
        /// Save the current state of a Workflow
        /// </summary>
        public void CmdWorkflowSave()
        {
            CodeDocument activeCode = ActiveCodeDocument();
            if (activeCode != null)
            {
                SaveCodeDocument(activeCode);
                return;
            }

            CustomWfDesigner.WorkflowSave();

            WorkflowDesignerEx activeDesigner = CustomWfDesigner.ActiveWorkflowDesignerEx;
            if (activeDesigner != null)
            {
                _ = CustomWfDesigner.UnsavedDocumentBuffers.Remove(CustomWfDesigner.GetLoadedFile(activeDesigner));
            }
        }

        /// <summary>
        /// Save all modified workflows
        /// </summary>
        public void CmdWorkflowSaveAll()
        {
            SaveAllChanges();
        }

        /// <summary>
        /// Save as the current state of a Workflow
        /// </summary>
        public void CmdWorkflowSaveAs()
        {
            CustomWfDesigner.WorkflowSaveAs();
        }

        /// <summary>
        /// Loads a Workflow into a new Workflow Designer instance
        /// </summary>
        public void CmdWorkflowOpen()
        {
            CustomWfDesigner.WorkflowOpen();
        }

        #endregion Files

        /// <summary>
        /// Creates a new Workflow Application instance and executes the Current Workflow
        /// </summary>
        public void CmdWorkflowRun()
        {
            CustomWfDesigner.WorkflowRun();
        }

        public void CmdWorkflowPause()
        {
            CustomWfDesigner.WorkflowPause();
        }

        /// <summary>
        /// Stops the Current Workflow
        /// </summary>
        public void CmdWorkflowStop()
        {
            CustomWfDesigner.WorkflowStop();
        }

        public void CmdUndo()
        {
            CustomWfDesigner.CmdUndo();
        }

        public void CmdRedo()
        {
            CustomWfDesigner.CmdRedo();
        }

        #region Visual Studio

        /// <summary>
        /// Create WF Activity Library from Visual Studio template
        /// </summary>
        public void CmdVsNewProjectFromTemplate()
        {
            VsTemplateProjectCreator creator = new VsTemplateProjectCreator();
            MvvmFactory.CreateWindow(creator, new VsTemplateProjectCreatorViewModel(), new VsTemplateProjectCreatorView(), ViewMode.ShowDialog);
            if (creator.IsCreate)
            {
                if (!CloseProject())
                {
                    return;
                }

                LoadVsProjectIntoStudio(creator.ProjectFilePath);
            }
        }

        /// <summary>
        /// Open a .sln/.csproj file in an external Visual Studio instance (always a new instance)
        /// </summary>
        /// <param name="path"></param>
        public void CmdVsOpenInVisualStudio(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                ShowDialogMessage(LocalizeHelper.Get("lang_msg_specify_path"));
                return;
            }

            try
            {
                VsProjectOpener.OpenInVisualStudio(path);
            }
            catch (Exception ex)
            {
                CustomWfDesigner.Log("Ошибка открытия в Visual Studio: " + ErrorText.Of(ex), (int)RpaCommon.Enums.LogLevel.Error);
                ShowDialogMessage(LocalizeHelper.Get("lang_msg_open_vs_error", ErrorText.Of(ex)));
            }
        }

        /// <summary>
        /// Фильтр диалога «Открыть VS-проект»: те же расширения, что понимает <see cref="IsVsProjectPath"/>.
        /// </summary>
        internal const string VsProjectFileFilter =
            "Visual Studio project (*.sln;*.csproj;*.vbproj)|*.sln;*.csproj;*.vbproj|All files (*.*)|*.*";

        /// <summary>
        /// Открывает VS-проект (.sln/.csproj) в студии: обычный диалог выбора файла с фильтром по типу
        /// файлов — как у «Открыть проект» для нативного проекта, без выбора «в VS или в студию».
        /// Открыть решение в Visual Studio можно из контекстного меню дерева проекта.
        /// </summary>
        public void CmdVsOpenProject()
        {
            string vsProjectFilePath = IOHelper.GetFilePath(VsProjectFileFilter);
            if (string.IsNullOrWhiteSpace(vsProjectFilePath))
            {
                return;
            }

            if (!CloseProject())
            {
                return;
            }

            LoadVsProjectIntoStudio(vsProjectFilePath);
        }

        /// <summary>
        /// Builds a .sln/.csproj project via MSBuild and logs the output.
        /// </summary>
        public void CmdVsBuild(string path)
        {
            CmdVsBuild(path, MsBuildLocator.ParseToolchain(Properties.Settings.Default.MsBuildToolchain));
        }

        /// <summary>
        /// Builds a .sln/.csproj project with an explicitly chosen MSBuild toolchain and logs the selected
        /// MSBuild.exe, its version and any fallback, so "which Visual Studio built this" is always visible.
        /// </summary>
        public void CmdVsBuild(string path, MsBuildToolchain toolchain)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                ShowDialogMessage(LocalizeHelper.Get("lang_msg_specify_path"));
                return;
            }

            CustomWfDesigner.Log(LocalizeHelper.Get("lang_msg_build_started", path), (int)RpaCommon.Enums.LogLevel.Info);

            VsBuildResult result = VsProjectBuilder.BuildWithToolchain(
                path,
                "Debug",
                toolchain,
                message => CustomWfDesigner.Log(message));

            if (result.Success)
            {
                CustomWfDesigner.Log(LocalizeHelper.Get("lang_msg_build_success"), (int)RpaCommon.Enums.LogLevel.Info);
            }
            else
            {
                CustomWfDesigner.Log(LocalizeHelper.Get("lang_msg_build_failed", result.ExitCode), (int)RpaCommon.Enums.LogLevel.Error);
            }
        }

        /// <summary>
        /// Обратная совместимость: загрузка VS-проекта идёт единым путём <see cref="LoadProject(string)"/>,
        /// который диспетчеризует native/VS через <see cref="ProjectManager.BuildTree"/>.
        /// </summary>
        private void LoadVsProjectIntoStudio(string path)
        {
            LoadProject(path);
        }

        /// <summary>
        /// Сохраняет состояние вкладок студии: вкладки дизайнера в их порядке, вкладки редактора кода и
        /// активную вкладку (<see cref="WorkflowSessionState"/>). Настройка — <c>DesignerFiles</c>
        /// (в ней же лежал старый формат — JSON-массив путей).
        /// </summary>
        internal void SaveSessionState()
        {
            if (_isRestoringSession || _isClosingProject)
            {
                return;
            }

            try
            {
                string projectPath = Properties.Settings.Default.LastLoadedProjectPath;
                if (string.IsNullOrWhiteSpace(projectPath))
                {
                    return;
                }

                List<string> workflowFiles = CustomWfDesigner.WorkflowDesigners
                    .Select(CustomWfDesigner.GetLoadedFile)
                    .Where(file => !string.IsNullOrWhiteSpace(file))
                    .ToList();

                List<string> codeFiles = OpenCodeDocuments
                    .Select(document => document.FilePath)
                    .Where(file => !string.IsNullOrWhiteSpace(file))
                    .ToList();

                WorkflowSessionState state = WorkflowSessionState.Create(
                    projectPath, workflowFiles, codeFiles, ActiveDocumentPath());

                string serialized = state.Serialize();

                // Единая настройка DesignerFiles остаётся как fallback и для совместимости со старыми
                // сборками; per-project сессия позволяет пережить переключение проектов.
                Properties.Settings.Default.DesignerFiles = serialized;
                Properties.Settings.Default.ProjectSessions = ProjectSessionStore.Set(
                    Properties.Settings.Default.ProjectSessions, projectPath, serialized);
                Properties.Settings.Default.Save();
            }
            catch (Exception ex)
            {
                CustomWfDesigner.Log($"Не удалось сохранить состояние вкладок: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Warn);
            }
        }

        /// <summary>Есть ли несохранённые изменения: workflow-вкладки или редакторы кода/XAML.</summary>
        public bool HasUnsavedChanges =>
            CustomWfDesigner.WorkflowDesigners.Any(d => d.IsEdited)
            || OpenCodeDocuments.Any(d => d.IsDirty)
            || CustomWfDesigner.UnsavedDocumentBuffers.Count > 0;

        /// <summary>
        /// Кнопка «Сохранить»: остановлено + есть активная вкладка + активная вкладка изменена
        /// (дизайнер — по <c>IsEdited</c>, редактор кода — по <c>IsDirty</c>).
        /// </summary>
        public bool CanSave
        {
            get
            {
                bool stopped = CustomWfDesigner.CustomWfDesignerState == CustomWfDesignerState.Stop;
                CodeDocument activeCode = ActiveCodeDocument();
                bool hasActiveDocument = CustomWfDesigner.ActiveWorkflowDesignerEx != null || activeCode != null;
                return DocumentSavePolicy.CanSave(
                    stopped,
                    hasActiveDocument,
                    CustomWfDesigner.ActiveWorkflowDesignerEx?.IsEdited == true,
                    activeCode?.IsDirty == true);
            }
        }

        /// <summary>
        /// Кнопка «Сохранить всё»: остановлено + изменён хотя бы один дизайнер или редактор кода/XAML.
        /// </summary>
        public bool CanSaveAll
        {
            get
            {
                return DocumentSavePolicy.CanSaveAll(
                    CustomWfDesigner.CustomWfDesignerState == CustomWfDesignerState.Stop,
                    CustomWfDesigner.WorkflowDesigners.Any(d => d.IsEdited),
                    OpenCodeDocuments.Any(d => d.IsDirty),
                    CustomWfDesigner.UnsavedDocumentBuffers.Count > 0);
            }
        }

        /// <summary>Пересчитывает кнопки сохранения после любого изменения вкладок/правок.</summary>
        private void NotifySaveStateChanged()
        {
            OnPropertyChanged(nameof(CanSave));
            OnPropertyChanged(nameof(CanSaveAll));
        }

        /// <summary>Смена активной вкладки панели документов пересчитывает «Сохранить» (активным может быть код).</summary>
        public void CmdActiveDocumentChanged()
        {
            NotifySaveStateChanged();
        }

        private void OpenCodeDocuments_CollectionChanged_ForSave(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (CodeDocument document in e.NewItems)
                {
                    document.PropertyChanged += CodeDocument_PropertyChanged;
                }
            }

            if (e.OldItems != null)
            {
                foreach (CodeDocument document in e.OldItems)
                {
                    document.PropertyChanged -= CodeDocument_PropertyChanged;
                }
            }

            NotifySaveStateChanged();
        }

        private void CodeDocument_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CodeDocument.IsDirty))
            {
                NotifySaveStateChanged();
            }
        }

        /// <summary>Редактор кода/XAML активной вкладки или <c>null</c>, если активна вкладка дизайнера.</summary>
        private CodeDocument ActiveCodeDocument()
        {
            string activePath = ActiveDocumentPath();
            if (string.IsNullOrWhiteSpace(activePath))
            {
                return null;
            }

            return OpenCodeDocuments.FirstOrDefault(d =>
                string.Equals(d.FilePath, activePath, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Сохраняет документ редактора кода/XAML, не давая исключению записи выйти наружу.</summary>
        private void SaveCodeDocument(CodeDocument document)
        {
            if (document == null)
            {
                return;
            }

            try
            {
                document.Save();
                _ = CustomWfDesigner.UnsavedDocumentBuffers.Remove(document.FilePath);
            }
            catch (Exception ex)
            {
                CustomWfDesigner.Log($"Не удалось сохранить {document.FilePath}: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Error);
                ShowDialogMessage(LocalizeHelper.Get("lang_msg_open_file_error", ErrorText.Of(ex)));
            }
        }

        /// <summary>Сохраняет все несохранённые изменения (workflow + редакторы кода/XAML).</summary>
        public void SaveAllChanges()
        {
            CustomWfDesigner.WorkflowSaveAll();

            foreach (CodeDocument document in OpenCodeDocuments.Where(d => d.IsDirty).ToList())
            {
                try
                {
                    document.Save();
                    _ = CustomWfDesigner.UnsavedDocumentBuffers.Remove(document.FilePath);
                }
                catch (Exception ex)
                {
                    CustomWfDesigner.Log($"Не удалось сохранить {document.FilePath}: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Error);
                    ShowDialogMessage(LocalizeHelper.Get("lang_msg_open_file_error", ErrorText.Of(ex)));
                }
            }

            foreach (UnsavedDocumentBuffer buffer in CustomWfDesigner.UnsavedDocumentBuffers.Snapshot())
            {
                try
                {
                    File.WriteAllText(buffer.FilePath, buffer.Text, new UTF8Encoding(false));
                    _ = CustomWfDesigner.UnsavedDocumentBuffers.Remove(buffer.FilePath);
                }
                catch (Exception ex)
                {
                    CustomWfDesigner.Log($"Не удалось сохранить {buffer.FilePath}: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Error);
                    ShowDialogMessage(LocalizeHelper.Get("lang_msg_open_file_error", ErrorText.Of(ex)));
                }
            }

        }

        /// <summary>
        /// Если есть несохранённые изменения — показывает темизированный диалог и выполняет выбор.
        /// Возвращает <c>true</c>, если действие можно продолжать (сохранено/проигнорировано),
        /// и <c>false</c>, если пользователь отменил.
        /// </summary>
        public bool ConfirmSaveOrDiscardChanges()
        {
            if (!HasUnsavedChanges)
            {
                return true;
            }

            UnsavedChangesResult result = UnsavedChangesDialog.Show(ViewModel?.View as MainView);

            switch (result)
            {
                case UnsavedChangesResult.Save:
                    SaveAllChanges();
                    return !HasUnsavedChanges;
                case UnsavedChangesResult.Discard:
                    CustomWfDesigner.UnsavedDocumentBuffers.Clear();
                    return true;
                default:
                    return false;
            }
        }



        /// <summary>
        /// Закрывает текущий проект: сохраняет порядок вкладок и, если есть несохранённые изменения,
        /// предлагает сохранить их на диск или в буфер проекта. При отмене проект остаётся открытым.
        /// </summary>
        public void CmdCloseProject()
        {
            _ = CloseProject();
        }

        /// <summary>
        /// Закрывает текущий проект. Возвращает <c>true</c>, если проект закрыт (или его не было),
        /// и <c>false</c>, если пользователь отменил закрытие.
        /// </summary>
        public bool CloseProject()
        {
            if (!HasUnsavedChanges)
            {
                return CloseProjectCore(null);
            }

            CloseProjectChangesResult result = CloseProjectChangesDialog.Show(ViewModel?.View as MainView);
            if (result == CloseProjectChangesResult.Cancel)
            {
                return false;
            }

            return CloseProjectCore(result);
        }

        /// <summary>
        /// Фактическое закрытие проекта: сохранение сессии/буферов и очистка вкладок и дерева.
        /// <paramref name="choice"/> — что делать с несохранёнными изменениями; <c>null</c>, когда
        /// изменений нет и диалог не показывался.
        /// </summary>
        internal bool CloseProjectCore(CloseProjectChangesResult? choice)
        {
            string projectPath = Properties.Settings.Default.LastLoadedProjectPath;

            if (choice == CloseProjectChangesResult.Save)
            {
                SaveAllChanges();
            }
            else if (choice == CloseProjectChangesResult.SaveToBuffer)
            {
                if (string.IsNullOrWhiteSpace(projectPath))
                {
                    // Проект не загружен: буфер проекта некуда положить, поэтому правки
                    // сохраняем на диск — иначе они бы потерялись.
                    SaveAllChanges();
                }
                else
                {
                    CaptureProjectBuffers(projectPath);
                }
            }

            // Финальное сохранение порядка вкладок (до очистки, пока активная вкладка ещё известна).
            SaveSessionState();

            _isClosingProject = true;
            try
            {
                // Явное закрытие всех вкладок панели документов: реакция моделей на Clear() и на
                // Reset коллекций вкладки не закрывает (вкладка NuGet, безымянные и откреплённые
                // вкладки оставались, а bulk-очистка панели не поднимала Closed и не снимала контент
                // из логического дерева менеджера). Закрытие идёт до очистки моделей и без уведомления
                // их обработчиков, поэтому буферы документов при закрытии проекта не стэшатся:
                // судьбой правок уже распорядился диалог «Сохранить / Сохранить в буфер / Отмена».
                (ViewModel?.View as MainView)?.CloseAllDocumentTabs();

                OpenCodeDocuments.Clear();
                CustomWfDesigner.ClearProject();
            }
            finally
            {
                _isClosingProject = false;
            }

            ClearProjectWorkspace();
            return true;
        }

        /// <summary>
        /// Кладёт несохранённые изменения текущего проекта в per-project хранилище буферов:
        /// изменённые дизайнеры, изменённые редакторы кода/XAML и уже застэшенные буферы.
        /// </summary>
        private void CaptureProjectBuffers(string projectPath)
        {
            List<ProjectUnsavedBufferEntry> entries = new List<ProjectUnsavedBufferEntry>();

            foreach (WorkflowDesignerEx designer in CustomWfDesigner.WorkflowDesigners.Where(d => d.IsEdited))
            {
                if (CustomWfDesigner.TryCaptureUnsavedBuffer(designer, out UnsavedDocumentBuffer buffer))
                {
                    entries.Add(ProjectUnsavedBufferEntry.FromBuffer(buffer));
                }
            }

            foreach (CodeDocument document in OpenCodeDocuments.Where(d => d.IsDirty))
            {
                entries.Add(new ProjectUnsavedBufferEntry
                {
                    FilePath = document.FilePath,
                    Text = document.Text,
                    Kind = "code"
                });
            }

            foreach (UnsavedDocumentBuffer buffer in CustomWfDesigner.UnsavedDocumentBuffers.Snapshot())
            {
                entries.Add(ProjectUnsavedBufferEntry.FromBuffer(buffer));
            }

            Properties.Settings.Default.ProjectUnsavedBuffers = ProjectUnsavedBuffersStore.Set(
                Properties.Settings.Default.ProjectUnsavedBuffers, projectPath, entries);
            Properties.Settings.Default.Save();
        }

        /// <summary>Очищает дерево проекта и путь к последнему открытому проекту.</summary>
        private void ClearProjectWorkspace()
        {
            ProjectManager.ProjectFolder = null;
            ProjectManager.FSNodes = new System.Collections.ObjectModel.ObservableCollection<FSNode>();
            Properties.Settings.Default.LastLoadedProjectPath = string.Empty;
            Properties.Settings.Default.Save();
        }

        /// <summary>
        /// Загружает несохранённые буферы проекта в коллекцию студии, чтобы восстановление вкладок
        /// подхватило их при повторном открытии.
        /// </summary>
        private void LoadProjectBuffers(string projectPath)
        {
            IReadOnlyList<ProjectUnsavedBufferEntry> buffers = ProjectUnsavedBuffersStore.Get(
                Properties.Settings.Default.ProjectUnsavedBuffers, projectPath);

            foreach (ProjectUnsavedBufferEntry entry in buffers)
            {
                UnsavedDocumentBuffer buffer = entry.ToBuffer();
                if (buffer != null)
                {
                    CustomWfDesigner.UnsavedDocumentBuffers.Set(buffer.FilePath, buffer.Text, buffer.Kind);
                }
            }
        }

        /// <summary>
        /// Переоткрывает уже открытые вкладки, для которых есть несохранённый буфер. Нужно после
        /// <see cref="CustomWfDesigner.LoadProject"/>: главная активность открыта свежей, а её
        /// несохранённый буфер должен восстановиться в той же вкладке.
        /// </summary>
        private void ReopenOpenDocumentsWithBuffers()
        {
            foreach (string loadedFile in CustomWfDesigner.WorkflowDesigners
                         .Select(CustomWfDesigner.GetLoadedFile)
                         .Where(file => !string.IsNullOrWhiteSpace(file))
                         .ToList())
            {
                if (CustomWfDesigner.UnsavedDocumentBuffers.Contains(loadedFile))
                {
                    CustomWfDesigner.RemoveDesignerByLoadedFile(loadedFile, stashUnsaved: false);
                }
            }

            foreach (string openCodePath in OpenCodeDocuments
                         .Select(document => document.FilePath)
                         .Where(file => !string.IsNullOrWhiteSpace(file))
                         .ToList())
            {
                if (CustomWfDesigner.UnsavedDocumentBuffers.Contains(openCodePath))
                {
                    CodeDocument document = OpenCodeDocuments.FirstOrDefault(
                        d => string.Equals(d.FilePath, openCodePath, StringComparison.OrdinalIgnoreCase));
                    _ = OpenCodeDocuments.Remove(document);
                }
            }
        }


        /// <summary>Путь активной вкладки панели документов (дизайнер или редактор кода/XAML).</summary>
        private string ActiveDocumentPath()
        {
            // Активную вкладку знает только панель документов: там и дизайнеры, и редакторы кода/XAML.
            // Раньше активным считался дизайнер (даже если на экране была вкладка кода), а без активного
            // дизайнера — последняя открытая вкладка кода: в сессии сохранялась не та вкладка.
            string activeFile = (ViewModel?.View as MainView)?.GetActiveDocumentPath();
            if (string.IsNullOrWhiteSpace(activeFile))
            {
                // Резерв, когда представления нет: активный дизайнер модели.
                activeFile = CustomWfDesigner.GetLoadedFile(CustomWfDesigner.ActiveWorkflowDesignerEx);
            }
            if (!string.IsNullOrWhiteSpace(activeFile))
            {
                return activeFile;
            }

            return null;
        }

        /// <summary>
        /// Восстанавливает сохранённые вкладки: открывает документы тем же путём, что и дерево проекта
        /// (<see cref="CmdTryLoadFile"/>), возвращает порядок вкладок дизайнера и активирует сохранённую.
        /// Несуществующие файлы и файлы чужого проекта отбрасывает <see cref="WorkflowSessionState"/>.
        /// <para>
        /// Вкладки предыдущего проекта не восстанавливаются: после закрытия проекта его сессия остаётся
        /// под своим ключом, а здесь читается только сессия открываемого проекта
        /// (<see cref="WorkflowSessionState.BelongsToProject"/> отсекает fallback с чужим проектом).
        /// </para>
        /// </summary>
        internal void RestoreSessionState(string projectPath)
        {
            try
            {
                string sessionJson;
                if (!ProjectSessionStore.TryGet(Properties.Settings.Default.ProjectSessions, projectPath, out sessionJson))
                {
                    // Fallback на одиночную настройку DesignerFiles оставлен только для миграции: в ней
                    // может лежать сессия предыдущего проекта, и возвращать его вкладки в открытый или
                    // созданный проект нельзя.
                    string legacy = Properties.Settings.Default.DesignerFiles;
                    sessionJson = WorkflowSessionState.BelongsToProject(legacy, projectPath) ? legacy : null;
                }

                WorkflowSessionState state = WorkflowSessionState.Deserialize(sessionJson, projectPath);

                LoadProjectBuffers(projectPath);
                ReopenOpenDocumentsWithBuffers();

                if (state.Documents.Count == 0)
                {
                    return;
                }

                foreach (WorkflowSessionDocument document in state.Documents)
                {
                    if (IsDocumentOpen(document.FilePath))
                    {
                        continue;
                    }

                    // Неизвестное расширение открывалось бы внешним приложением — такого при
                    // восстановлении сессии быть не должно.
                    if (!document.IsWorkflow && CodeLanguageProvider.GetLanguageForExtension(document.FilePath) == null)
                    {
                        continue;
                    }

                    try
                    {
                        CmdTryLoadFile(document.FilePath);
                    }
                    catch (Exception ex)
                    {
                        CustomWfDesigner.Log($"Не удалось восстановить вкладку {document.FilePath}: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Warn);
                    }
                }

                // Вкладка, которую не удалось загрузить, не должна остаться в панели без содержимого:
                // она прячет заглушку пустого дизайнера (вариант А этапа 4 плана
                // Designer_EmptyState_Fix_Plan.md).
                DocGroupHelper.GetInstance()?.DropContentlessDocuments();

                CustomWfDesigner.ApplyDocumentOrder(state.Documents.Where(d => d.IsWorkflow).Select(d => d.FilePath));

                if (!string.IsNullOrWhiteSpace(state.ActiveDocument))
                {
                    ActivateDocument(state.ActiveDocument);
                }
            }
            catch (Exception ex)
            {
                CustomWfDesigner.Log($"Не удалось восстановить состояние вкладок: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Warn);
            }
        }

        private bool IsDocumentOpen(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return true;
            }

            return CustomWfDesigner.WorkflowDesigners.Any(
                       d => string.Equals(CustomWfDesigner.GetLoadedFile(d), filePath, StringComparison.OrdinalIgnoreCase))
                   || OpenCodeDocuments.Any(
                       d => string.Equals(d.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
        }

        private void ActivateDocument(string filePath)
        {
            if (CustomWfDesigner.WorkflowDesigners.Any(
                    d => string.Equals(CustomWfDesigner.GetLoadedFile(d), filePath, StringComparison.OrdinalIgnoreCase)))
            {
                _ = CustomWfDesigner.SetActiveDesigner(filePath);
                return;
            }

            (ViewModel?.View as MainView)?.ActivateCodeDocument(filePath);
        }
        private static void ClearInvalidLastProjectPath(string invalidPath)
        {
            if (string.IsNullOrWhiteSpace(invalidPath))
            {
                return;
            }

            if (Properties.Settings.Default.LastLoadedProjectPath == invalidPath)
            {
                Properties.Settings.Default.LastLoadedProjectPath = string.Empty;
                Properties.Settings.Default.Save();
            }
        }

        #endregion Visual Studio

        #endregion Commands
    }
}
