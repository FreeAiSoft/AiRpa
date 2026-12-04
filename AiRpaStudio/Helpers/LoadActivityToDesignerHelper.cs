using System;
using System.Activities.Debugger;
using System.Activities.Presentation;
using System.Activities.Presentation.Debug;
using System.Activities.Presentation.Hosting;
using System.Activities.Presentation.Model;
using System.Activities.Presentation.Services;
using System.Activities.Presentation.View;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls.Primitives;
using Newtonsoft.Json;
using RPA.Core;
using RPA.Core.Services;
using RPA.Chat.Services.Workflow;
using RPA.Core.Workflow;
using RPA.Logging;

namespace RPA.Helpers
{
    internal class LoadActivityToDesignerHelper
    {
        /// <summary>
        /// Creates a new Workflow Designer instance with C# Expression Editor
        /// </summary>
        /// <param name="sourceFile">Workflow FileName</param>
        /// <param name="looseTypeRegistry">Реестр вложенных XAML-активностей для loose-загрузки (<c>null</c> — штатный путь).</param>
        /// <param name="xamlText">Текст XAML для загрузки из памяти (буфер редактора кода); <c>null</c> — читать файл с диска.</param>
        internal static WorkflowDesignerEx LoadActivityToDesigner(string sourceFile, WorkflowTypeRegistry looseTypeRegistry = null, string xamlText = null, bool loadInBackground = false)
        {
            OpenDocumentTimer.Begin("LoadActivityToDesigner: начало");
            if (string.IsNullOrWhiteSpace(sourceFile)
                || !sourceFile.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(sourceFile))
            {
                return null;
            }

            // проверяем не загружена ли уже активность в какой-либо дизайнер
            WorkflowDesignerEx workflowDesignerEx = GetDesignerByFile(sourceFile);
            OpenDocumentTimer.Mark("LoadActivityToDesigner: GetDesignerByFile");

            if (workflowDesignerEx == null)
            {
                string projectFilePath = FindProjectFilePath();
                bool isVisualBasic = IsVisualBasicWorkflow(projectFilePath, sourceFile, xamlText);
                OpenDocumentTimer.Mark("LoadActivityToDesigner: FindProjectFilePath + IsVisualBasicWorkflow");

                workflowDesignerEx = CreateDesigner(sourceFile, looseTypeRegistry, isVisualBasic);
                AddDesignerToStudio(workflowDesignerEx);
                OpenDocumentTimer.Mark("LoadActivityToDesigner: CreateDesigner + AddDocument (вкладка)");



                if (loadInBackground)
                {
                    // Единый фоновый путь для всех веток открытия: вкладка уже показана с кольцом,
                    // чтение XAML и подготовка зависимостей идут в фоне, Load возвращается на UI-поток.
                    BeginBackgroundLoad(workflowDesignerEx, sourceFile, projectFilePath, xamlText, looseTypeRegistry);
                }
                else if (looseTypeRegistry != null && projectFilePath != null && HasPackagesConfig(projectFilePath))
                {
                    // Loose-путь тоже может использовать внешние NuGet-активности
                    // (clr-namespace:...;assembly=...): зависимости пакетов готовятся в фоне,
                    // затем XAML грузится loose-путём на UI-потоке.
                    BeginPackageAwareLoad(workflowDesignerEx, sourceFile, projectFilePath, xamlText, looseTypeRegistry);
                }
                else if (looseTypeRegistry != null)
                {
                    // Нет packages.config: открываем loose синхронно, без подготовки зависимостей.
                    LooseXamlDesignerLoader.Open(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
                    OpenDocumentTimer.Mark("LoadActivityToDesigner: LooseXamlDesignerLoader.Open");
                    RegenerateMappings(workflowDesignerEx);
                    OpenDocumentTimer.Mark("LoadActivityToDesigner: RegenerateMappings");
                    FinalizeAfterLoad(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
                    OpenDocumentTimer.Mark("LoadActivityToDesigner: FinalizeAfterLoad");
                }
                else if (projectFilePath != null && HasPackagesConfig(projectFilePath))
                {
                    // Вкладка уже показана; зависимости пакетов готовятся в фоне, затем XAML
                    // загружается на UI-потоке. Кольцо прогресса управляется IsDependencyLoading.
                    BeginPackageAwareLoad(workflowDesignerEx, sourceFile, projectFilePath, xamlText, null);
                }
                else
                {
                    try
                    {
                        LoadStandard(workflowDesignerEx, sourceFile, xamlText);
                    }
                    catch (Exception ex)
                    {
                        DesignerErrorReporter.Report(DesignerErrorCapture.Capture(sourceFile, ex));
                        throw;
                    }
                    OpenDocumentTimer.Mark("LoadActivityToDesigner: LoadStandard");

                    RegenerateMappings(workflowDesignerEx);
                    OpenDocumentTimer.Mark("LoadActivityToDesigner: RegenerateMappings");
                    FinalizeAfterLoad(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
                    OpenDocumentTimer.Mark("LoadActivityToDesigner: FinalizeAfterLoad");
                }
            }
            else
            {
                // Документ уже открывается в фоне: вкладка догрузится сама, финализировать нечего.
                if (workflowDesignerEx.IsDependencyLoading)
                {
                    return workflowDesignerEx;
                }

                FinalizeAfterLoad(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
                OpenDocumentTimer.Mark("LoadActivityToDesigner: FinalizeAfterLoad (уже открыт)");
            }

            return workflowDesignerEx;
        }

        private static void SaveAfterLoadIfNeeded(WorkflowDesignerEx workflowDesignerEx, string sourceFile, WorkflowTypeRegistry looseTypeRegistry, string xamlText)
        {
            // Сохранение после загрузки (нормализация XAML) не должно ломать открытие воркфлоу:
            // файл может быть занят другим процессом (OneDrive, антивирус, индексатор, вторая копия
            // студии, ранее открытый StreamReader) — раньше необработанный IOException из Save
            // всплывал наружу и ронял отладчик в CustomWfDesigner.WorkflowOpen().
            if (looseTypeRegistry == null && !IsInsideWorkflowProject(sourceFile) && xamlText == null)
            {
                SaveAfterLoad(workflowDesignerEx, sourceFile);
            }
        }

        private static WorkflowDesignerEx CreateDesigner(string sourceFile, WorkflowTypeRegistry looseTypeRegistry, bool isVisualBasic)
        {
            var workflowDesignerEx = new WorkflowDesignerEx(isVisualBasic);

            // Среда дизайнера — одна на все пути открытия (студия, стенд конструктора, MCP):
            // DesignerConfigurationService (.NET Framework 4.5 + LoadingFromUntrustedSourceEnabled),
            // Roslyn-редактор выражений, IExpressionEditorService, IValidationErrorService.
            // Дублировать эти установки нельзя: расхождение путей даёт «работает в одном
            // инструменте, ломается в другом» (`конвейер генерации XAML`, п. 2.3).
            WfDesignerEnvironment.Configure(workflowDesignerEx);

            if (looseTypeRegistry != null)
            {
                workflowDesignerEx.LooseTypeRegistry = looseTypeRegistry;
            }
            else
            {
                // Перехватываем ошибки загрузки, которые дизайнер отдаёт через IXamlLoadErrorService
                // (родной баннер «workflow designer encountered problems…»), сохраняя штатное поведение.
                var existing = workflowDesignerEx.Context.Services.GetService<IXamlLoadErrorService>();
                workflowDesignerEx.Context.Services.Publish<IXamlLoadErrorService>(
                    new CapturingXamlLoadErrorService(sourceFile, existing));
            }

            // WorkflowFileItem нужен DocGroupHelper и GetLoadedFile ещё до Load: вкладка добавляется
            // до загрузки документа, когда зависимости пакетов готовятся в фоне.
            workflowDesignerEx.Context.Items.SetValue(new WorkflowFileItem { LoadedFile = sourceFile });

            return workflowDesignerEx;
        }

        private static void AddDesignerToStudio(WorkflowDesignerEx workflowDesignerEx)
        {
#pragma warning disable IDE0004 // Remove Unnecessary Cast
            CustomWfDesigner.GetInstance().WorkflowDesigners.Add(workflowDesignerEx);
            CustomWfDesigner.GetInstance().ActiveWorkflowDesignerEx = workflowDesignerEx;

            CommandService commandService = new CommandService(workflowDesignerEx);
            workflowDesignerEx.Context.Services.Publish<ICommandService>(commandService);
        }

        private static void LoadStandard(WorkflowDesignerEx workflowDesignerEx, string sourceFile, string xamlText)
        {
            if (xamlText != null)
            {
                // Загрузка из несохранённого буфера (симметрично loose-пути): диск не читаем,
                // WorkflowFileItem дизайнер сам не кладёт — выставляем вручную.
                workflowDesignerEx.Text = xamlText;
                workflowDesignerEx.Load();
                workflowDesignerEx.Context.Items.SetValue(new WorkflowFileItem { LoadedFile = sourceFile });
            }
            else
            {
                workflowDesignerEx.Load(sourceFile);
            }
        }

        private static void RegenerateMappings(WorkflowDesignerEx workflowDesignerEx)
        {
            try
            {
                DebuggerMappingsHelper.RegenerateSourceDebuggerMappings(workflowDesignerEx);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ErrorText.Of(ex));
            }
        }

        private static void FinalizeAfterLoad(WorkflowDesignerEx workflowDesignerEx, string sourceFile, WorkflowTypeRegistry looseTypeRegistry, string xamlText, bool deferHeavyWork = false)
        {
            SetVariablesStyle(workflowDesignerEx);

            // Инициализировать отслеживание VariableDesigner
            workflowDesignerEx.DesignerVariableContextMenuService.InitializeVariableDesignerTracking();

            if (deferHeavyWork)
            {
                DeferHeavyFinalization(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
            }
            else
            {
                SetCurrentWorkflowFile(workflowDesignerEx);
                LoadBreakpoints(workflowDesignerEx, sourceFile);
                SaveAfterLoadIfNeeded(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
            }
        }




        private static void DeferHeavyFinalization(WorkflowDesignerEx workflowDesignerEx, string sourceFile, WorkflowTypeRegistry looseTypeRegistry, string xamlText)
        {
            RunOnUiThread(() =>
            {
                SetCurrentWorkflowFile(workflowDesignerEx);
                LoadBreakpoints(workflowDesignerEx, sourceFile);

                if (looseTypeRegistry == null && !IsInsideWorkflowProject(sourceFile) && xamlText == null)
                {
                    SaveAfterLoadInBackground(workflowDesignerEx, sourceFile);
                }
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        private static void SaveAfterLoadInBackground(WorkflowDesignerEx workflowDesignerEx, string sourceFile)
        {
            // Сериализация остаётся на UI-потоке (дизайнер привязан к диспетчеру), а запись на диск
            // уходит в фон — нормализация не должна задерживать первый кадр вкладки.
            string xamlText;
            try
            {
                workflowDesignerEx.Flush();
                xamlText = workflowDesignerEx.Text;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ErrorText.Of(ex));
                return;
            }

            _ = System.Threading.Tasks.Task.Run(() => WriteTextAfterLoad(sourceFile, xamlText));
        }

        private static void WriteTextAfterLoad(string sourceFile, string xamlText)
        {
            const int attempts = 3;

            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                try
                {
                    File.WriteAllText(sourceFile, xamlText);
                    return;
                }
                catch (Exception ex) when (!(ex is IOException) && !(ex is UnauthorizedAccessException))
                {
                    throw;
                }
                catch (Exception) when (attempt < attempts)
                {
                    System.Threading.Thread.Sleep(100 * attempt);
                }
                catch (Exception ex)
                {
                    CustomWfDesigner.GetInstance().Log(
                        $"Воркфлоу {sourceFile} загружен, но не пересохранён: файл занят другим процессом или доступен только для чтения — {ErrorText.Of(ex)}",
                        (int)RpaCommon.Enums.LogLevel.Warn);
                }
            }
        }

        private static void BeginBackgroundLoad(
            WorkflowDesignerEx workflowDesignerEx,
            string sourceFile,
            string projectFilePath,
            string xamlText,
            WorkflowTypeRegistry looseTypeRegistry)
        {
            workflowDesignerEx.IsDependencyLoading = true;
            OpenDocumentTimer.Mark("BeginBackgroundLoad: подготовка (фон) запущена");
            Trace($"[Designer] файл «{sourceFile}»: фоновая подготовка документа");

            _ = System.Threading.Tasks.Task.Run(() =>
            {
                string preparedText = xamlText;
                try
                {
                    if (preparedText == null)
                    {
                        preparedText = File.ReadAllText(sourceFile);
                        OpenDocumentTimer.Mark("BeginBackgroundLoad: XAML прочитан с диска");
                    }

                    if (projectFilePath != null && HasPackagesConfig(projectFilePath))
                    {
                        NuGetActivityPaletteLoader.EnsureDependencies(projectFilePath);
                        OpenDocumentTimer.Mark("BeginBackgroundLoad: EnsureDependencies завершён");
                    }
                }
                catch (Exception ex)
                {
                    Error($"[Designer] фоновая подготовка «{sourceFile}» не удалась: {ErrorText.Of(ex)}");
                    // Если прочитать текст в фоне не удалось, дизайнер прочитает файл сам на UI-потоке
                    // и вернёт ту же ошибку штатным путём.
                    preparedText = xamlText;
                }

                return preparedText;
            }).ContinueWith(prepareTask =>
            {
                string preparedText = prepareTask.IsFaulted || prepareTask.IsCanceled
                    ? xamlText
                    : prepareTask.Result;

                RunOnUiThread(() =>
                {
                    try
                    {
                        Trace($"[Designer] подготовка завершена, открываю XAML «{sourceFile}»");
                        OpenDocumentTimer.Mark("BeginBackgroundLoad: Load на UI-потоке");

                        if (looseTypeRegistry != null)
                        {
                            LooseXamlDesignerLoader.Open(workflowDesignerEx, sourceFile, looseTypeRegistry, preparedText);
                        }
                        else
                        {
                            LoadStandard(workflowDesignerEx, sourceFile, preparedText);
                        }

                        OpenDocumentTimer.Mark("BeginBackgroundLoad: Load завершён");
                        RegenerateMappings(workflowDesignerEx);
                        FinalizeAfterLoad(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText, deferHeavyWork: true);
                        OpenDocumentTimer.Mark("BeginBackgroundLoad: FinalizeAfterLoad");
                        Trace($"[Designer] XAML загружен: «{sourceFile}»");
                    }
                    catch (Exception ex)
                    {
                        Error($"[Designer] загрузка XAML не удалась «{sourceFile}»: {ErrorText.Of(ex)}");
                        DesignerErrorReporter.Report(DesignerErrorCapture.Capture(sourceFile, ex));
                    }
                    finally
                    {
                        workflowDesignerEx.IsDependencyLoading = false;
                    }
                });
            }, System.Threading.Tasks.TaskScheduler.Default);
        }



        private static void BeginPackageAwareLoad(
            WorkflowDesignerEx workflowDesignerEx,
            string sourceFile,
            string projectFilePath,
            string xamlText,
            WorkflowTypeRegistry looseTypeRegistry)
        {
            workflowDesignerEx.IsDependencyLoading = true;
            OpenDocumentTimer.Mark("BeginPackageAwareLoad: EnsureDependencies (фон) запущен");
            Trace($"[Designer] файл «{sourceFile}»: ожидание зависимостей проекта «{projectFilePath}»");

            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    NuGetActivityPaletteLoader.EnsureDependencies(projectFilePath);
                    OpenDocumentTimer.Mark("BeginPackageAwareLoad: EnsureDependencies завершён");
                }
                catch (Exception ex)
                {
                    Error($"[Designer] подготовка зависимостей не удалась: {ErrorText.Of(ex)}");
                }
            }).ContinueWith(_ =>
            {
                RunOnUiThread(() =>
                {
                    try
                    {
                        Trace($"[Designer] зависимости готовы, открываю XAML «{sourceFile}»");
                        OpenDocumentTimer.Mark("BeginPackageAwareLoad: Load на UI-потоке");

                        if (looseTypeRegistry != null)
                        {
                            LooseXamlDesignerLoader.Open(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
                        }
                        else
                        {
                            LoadStandard(workflowDesignerEx, sourceFile, xamlText);
                        }

                        OpenDocumentTimer.Mark("BeginPackageAwareLoad: Load завершён");
                        RegenerateMappings(workflowDesignerEx);
                        FinalizeAfterLoad(workflowDesignerEx, sourceFile, looseTypeRegistry, xamlText);
                        OpenDocumentTimer.Mark("BeginPackageAwareLoad: FinalizeAfterLoad");
                        Trace($"[Designer] XAML загружен: «{sourceFile}»");
                    }
                    catch (Exception ex)
                    {
                        Error($"[Designer] загрузка XAML не удалась «{sourceFile}»: {ErrorText.Of(ex)}");
                        DesignerErrorReporter.Report(DesignerErrorCapture.Capture(sourceFile, ex));
                    }
                    finally
                    {
                        workflowDesignerEx.IsDependencyLoading = false;
                    }
                });
            }, System.Threading.Tasks.TaskScheduler.Default);
        }

        private static void RunOnUiThread(Action action)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                action();
                return;
            }

            dispatcher.BeginInvoke(action);
        }

        private static void RunOnUiThread(Action action, System.Windows.Threading.DispatcherPriority priority)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                action();
                return;
            }

            // Даже на UI-потоке откладываем до указанного приоритета: ApplicationIdle означает
            // «после первого кадра», а не «немедленно».
            dispatcher.BeginInvoke(priority, action);
        }

        private static void Trace(string message)
        {
            RPA.Logging.Log.Loading(message, (int)RpaCommon.Enums.LogLevel.Trace);
        }

        private static void Error(string message)
        {
            RPA.Logging.Log.Loading(message, (int)RpaCommon.Enums.LogLevel.Error);
        }
        private static string FindProjectFilePath()
        {
            RPA.Entities.Project project = CustomWfDesigner.GetInstance().Project;
            if (project == null)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(project.ProjectFilePath))
            {
                return project.ProjectFilePath;
            }

            if (!string.IsNullOrWhiteSpace(project.ProjectDirPath))
            {
                try
                {
                    return Directory.GetFiles(project.ProjectDirPath, "*.csproj", SearchOption.TopDirectoryOnly).FirstOrDefault();
                }
                catch (Exception)
                {
                    return null;
                }
            }

            return null;
        }

        private static bool HasPackagesConfig(string projectFilePath)
        {
            if (string.IsNullOrWhiteSpace(projectFilePath))
            {
                return false;
            }

            string directory = Path.GetDirectoryName(projectFilePath);
            return !string.IsNullOrWhiteSpace(directory)
                   && File.Exists(Path.Combine(directory, "packages.config"));
        }

        /// <summary>
        /// True, если документ относится к VB Workflow-проекту: файл проекта .vbproj или
        /// выражения XAML записаны в Visual Basic-синтаксисе.
        /// </summary>
        private static bool IsVisualBasicWorkflow(string projectFilePath, string sourceFile, string xamlText)
        {
            if (!string.IsNullOrWhiteSpace(projectFilePath)
                && projectFilePath.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (xamlText != null)
            {
                return WorkflowExpressionLanguageDetector.OfText(xamlText)
                    == WorkflowExpressionLanguage.VisualBasic;
            }

            return WorkflowExpressionLanguageDetector.OfFile(sourceFile)
                == WorkflowExpressionLanguage.VisualBasic;
        }

        /// <summary>
        /// Сохраняет воркфлоу сразу после загрузки (нормализация XAML в дизайнере).
        /// Кратковременная блокировка файла (антивирус, индексатор, OneDrive) переживается повторами,
        /// длительная — только предупреждением в лог: дизайнер всё равно должен открыться, а не падать
        /// с <see cref="IOException"/> наружу. Ранее необработанное исключение из Save останавливало
        /// отладчик в <see cref="CustomWfDesigner.WorkflowOpen"/>.
        /// </summary>
        /// <summary>
        /// Файл принадлежит текущему WF-проекту студии. Такие файлы открываются loose-путём (без сборки
        /// и без DLL), поэтому штатная «нормализация после загрузки» (<c>designer.Save</c>) их не должна
        /// касаться: эталонный проект обязан только читаться, а не перезаписываться при открытии.
        /// </summary>
        private static bool IsInsideWorkflowProject(string sourceFile)
        {
            RPA.Entities.Project project = CustomWfDesigner.GetInstance().Project;

            if (project == null
                || !project.IsWorkflowProject
                || string.IsNullOrWhiteSpace(project.ProjectDirPath)
                || string.IsNullOrWhiteSpace(sourceFile))
            {
                return false;
            }

            string projectDir = Path.GetFullPath(project.ProjectDirPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            return Path.GetFullPath(sourceFile).StartsWith(projectDir, StringComparison.OrdinalIgnoreCase);
        }

        private static void SaveAfterLoad(WorkflowDesigner designer, string sourceFile)
        {
            const int attempts = 3;

            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                try
                {
                    designer.Save(sourceFile);
                    return;
                }
                catch (Exception ex) when (!(ex is IOException) && !(ex is UnauthorizedAccessException))
                {
                    throw;
                }
                catch (Exception) when (attempt < attempts)
                {
                    // файл освободится через мгновение — ждём и пробуем снова
                    System.Threading.Thread.Sleep(100 * attempt);
                }
                catch (Exception ex)
                {
                    CustomWfDesigner.GetInstance().Log(
                        $"Воркфлоу {sourceFile} загружен, но не пересохранён: файл занят другим процессом или доступен только для чтения — {ErrorText.Of(ex)}",
                        (int)RpaCommon.Enums.LogLevel.Warn);
                }
            }
        }

        /// <summary>Имя shell bar в шаблоне <c>DesignerView</c>.</summary>
        private const string ShellBarElementName = WfDesignerTheme.ShellBarElementName;

        /// <summary>
        /// Оформление shell bar дизайнера. Поверхность <c>DesignerView</c> строится шаблоном только после
        /// того, как вьюха попадёт в визуальное дерево, а это делает <see cref="DocGroupHelper.AddDocument"/>
        /// уже после загрузки файла. Поэтому <c>shellBar</c> при первом проходе может отсутствовать — тогда
        /// оформление откладывается до <see cref="FrameworkElement.Loaded"/>, иначе метод ничего не делает
        /// (раньше здесь падал <c>Enumerable.First</c> и дизайнер не открывался вовсе).
        /// </summary>
        private static void SetVariablesStyle(WorkflowDesignerEx workflowDesignerEx)
        {
            if (!(workflowDesignerEx?.View is FrameworkElement view))
            {
                return;
            }

            if (TryApplyShellBarStyle(view))
            {
                return;
            }

            void onLoaded(object sender, RoutedEventArgs args)
            {
                view.Loaded -= onLoaded;

                if (TryApplyShellBarStyle(view))
                {
                    return;
                }
            }

            view.Loaded += onLoaded;
        }

        /// <summary>
        /// Применяет оформление к shell bar, если он уже есть в дереве. Возвращает <c>true</c>, когда элемент
        /// найден. Не бросает: отсутствие shell bar — нормальное состояние до построения шаблона
        /// <c>DesignerView</c> (именно на этом падал прежний <c>Enumerable.First</c>).
        /// </summary>
        internal static bool TryApplyShellBarStyle(DependencyObject view)
        {
            if (WfDesignerTheme.FindByName(view, ShellBarElementName) is StatusBar shellBar)
            {
                ApplyShellBarStyle(shellBar);
                return true;
            }

            return false;
        }

        private static void ApplyShellBarStyle(StatusBar shellBar)
        {
            // Цвета только из палитры: именованный серый не следовал теме (страж — WfDesignerThemeTests).
            WfDesignerTheme.ThemeShellBar(shellBar, StudioPalette.Active);
        }

        /// <summary>
        /// Get Designer By laoded File
        /// </summary>
        /// <param name="sourceFile"></param>
        /// <returns></returns>
        public static WorkflowDesignerEx GetDesignerByFile(string sourceFile)
        {
            return CustomWfDesigner.GetInstance().WorkflowDesigners
                .FirstOrDefault(d => ((WorkflowFileItem)d.Context.Items.First(i => i.ItemType == typeof(WorkflowFileItem))).LoadedFile == sourceFile);
        }

        private static void SetCurrentWorkflowFile(WorkflowDesignerEx workflowDesignerEx)
        {
            Properties.Settings.Default.CurrentWorkflowFile = workflowDesignerEx.Context.Items.GetValue<WorkflowFileItem>().LoadedFile;
            Properties.Settings.Default.Save();
        }

        internal static void LoadBreakpoints(WorkflowDesigner designer, string filePath)
        {
            try
            {
                List<BreakpointStore.BreakpointRecord> records = BreakpointStore.Load(filePath);
                if (records == null)
                {
                    records = TryImportLegacySidecar(filePath);
                }

                if (records == null || records.Count == 0)
                {
                    return;
                }

                DebuggerService debuggerService = (DebuggerService)designer.DebugManagerView;
                if (debuggerService == null)
                {
                    return;
                }

                WorkflowDesignerEx designerEx = designer as WorkflowDesignerEx;
                foreach (BreakpointStore.BreakpointRecord bp in records)
                {
                    SourceLocation sourceLocation = ResolveBreakpointLocation(designerEx, filePath, bp);
                    if (sourceLocation == null)
                    {
                        // «Призрак»: точка не привязана к живой активности. Не вставляем её,
                        // иначе она дождётся новой активности, вставленной на те же координаты.
                        continue;
                    }
                    BreakpointTypes breakpointType = (BreakpointTypes)bp.BreakpointType;
                    if (breakpointType == BreakpointTypes.None)
                    {
                        breakpointType = BreakpointTypes.Bounded | BreakpointTypes.Enabled;
                    }

                    debuggerService.InsertBreakpoint(sourceLocation, breakpointType);

                    // Проверка дубликатов перед добавлением точки останова
                    if (designerEx != null && !designerEx.BreakpointList.Contains(sourceLocation))
                    {
                        designerEx.BreakpointList.Add(sourceLocation);
                    }
                }
            }
            catch (Exception ex)
            {
                CustomWfDesigner.GetInstance().Log($"Ошибка при загрузке точек останова: {ex}", (int)RpaCommon.Enums.LogLevel.Error);
            }
        }

        /// <summary>
        /// Восстанавливает SourceLocation точки: сначала по стабильному якорю Activity.Id
        /// (точка переживает сдвиг строк после правки), затем — по сохранённым координатам. Если точка не привязана к живой активности, возвращается <c>null</c>.
        /// </summary>
        private static SourceLocation ResolveBreakpointLocation(WorkflowDesignerEx designerEx, string filePath, BreakpointStore.BreakpointRecord bp)
        {
            if (designerEx != null && !string.IsNullOrWhiteSpace(bp.ActivityId))
            {
                SourceLocation anchored = FindByActivityId(designerEx.DesignerSourceLocationMapping, bp.ActivityId, bp.DisplayName);
                if (anchored != null)
                {
                    return anchored;
                }
            }

            return FindByCoordinates(designerEx?.DesignerSourceLocationMapping, bp)
                ?? (designerEx == null ? new SourceLocation(filePath, bp.StartLine, bp.StartColumn, bp.EndLine, bp.EndColumn) : null);
        }

        private static SourceLocation FindByActivityId(Dictionary<object, SourceLocation> mapping, string activityId, string displayName)
        {
            if (mapping == null || mapping.Count == 0 || string.IsNullOrWhiteSpace(activityId))
            {
                return null;
            }

            // 1. Точное совпадение QualifiedId.
            foreach (KeyValuePair<object, SourceLocation> entry in mapping)
            {
                if (entry.Key is System.Activities.Activity activity && string.Equals(activity.Id, activityId, StringComparison.Ordinal))
                {
                    return entry.Value;
                }
            }

            // 2. Совпадение по последней компоненте QualifiedId (устойчиво к сдвигу корня x:Class).
            string lastStored = LastIdComponent(activityId);
            if (lastStored == null)
            {
                return null;
            }

            SourceLocation fallback = null;
            foreach (KeyValuePair<object, SourceLocation> entry in mapping)
            {
                if (!(entry.Key is System.Activities.Activity activity))
                {
                    continue;
                }

                if (LastIdComponent(activity.Id) != lastStored)
                {
                    continue;
                }

                if (fallback == null)
                {
                    fallback = entry.Value;
                }

                if (!string.IsNullOrWhiteSpace(displayName) && string.Equals(activity.DisplayName, displayName, StringComparison.Ordinal))
                {
                    return entry.Value;
                }
            }

            return fallback;
        }

        private static SourceLocation FindByCoordinates(Dictionary<object, SourceLocation> mapping, BreakpointStore.BreakpointRecord bp)
        {
            if (mapping == null || mapping.Count == 0 || bp == null)
            {
                return null;
            }

            foreach (KeyValuePair<object, SourceLocation> entry in mapping)
            {
                SourceLocation location = entry.Value;
                if (location != null
                    && location.StartLine == bp.StartLine
                    && location.StartColumn == bp.StartColumn
                    && location.EndLine == bp.EndLine
                    && location.EndColumn == bp.EndColumn)
                {
                    return location;
                }
            }

            return null;
        }

        private static string LastIdComponent(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            int index = id.LastIndexOf('.');
            return index >= 0 ? id.Substring(index + 1) : id;
        }

        /// <summary>
        /// Разовый перенос точек из легаси sidecar (<c>&lt;file&gt;.breakpoints</c>) в новый
        /// пользовательский store. Файл проекта не удаляется — только читается один раз при миграции.
        /// </summary>
        private static List<BreakpointStore.BreakpointRecord> TryImportLegacySidecar(string filePath)
        {
            string sidecar = filePath + ".breakpoints";
            if (!File.Exists(sidecar))
            {
                return null;
            }

            try
            {
                List<BreakpointData> legacy = JsonConvert.DeserializeObject<List<BreakpointData>>(File.ReadAllText(sidecar));
                if (legacy == null || legacy.Count == 0)
                {
                    return null;
                }

                int defaultType = (int)(BreakpointTypes.Bounded | BreakpointTypes.Enabled);
                List<BreakpointStore.BreakpointRecord> records = legacy
                    .Select(bp => new BreakpointStore.BreakpointRecord
                    {
                        StartLine = bp.StartLine,
                        StartColumn = bp.StartColumn,
                        EndLine = bp.EndLine,
                        EndColumn = bp.EndColumn,
                        BreakpointType = defaultType
                    })
                    .ToList();

                BreakpointStore.Save(filePath, records);
                return records;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Ensures that netstandard.dll reference is added to the workflow
        /// </summary>
#pragma warning disable IDE0051 // Remove unused private members
        private static void EnsureNetstandardReference(WorkflowDesignerEx workflowDesignerEx)
#pragma warning restore IDE0051 // Remove unused private members
        {
            try
            {
                ModelService modelService = workflowDesignerEx.Context.Services.GetService<ModelService>();
                if (modelService == null)
                {
                    CustomWfDesigner.GetInstance().Log("Failed to get ModelService for adding netstandard reference", (int)RpaCommon.Enums.LogLevel.Warn);
                    return;
                }

                ModelItem root = modelService.Root;
                if (root == null)
                {
                    CustomWfDesigner.GetInstance().Log("Failed to get root ModelItem for adding netstandard reference", (int)RpaCommon.Enums.LogLevel.Warn);
                    return;
                }

                // Get TextExpression.ReferencesForImplementation
                ModelProperty referencesProperty = root.Properties["TextExpression.ReferencesForImplementation"];
                if (referencesProperty == null)
                {
                    System.Diagnostics.Debug.WriteLine("⚠ TextExpression.ReferencesForImplementation property not found in workflow. This is normal for workflows without C# expressions.");
                    return;
                }

                ModelItemCollection references = referencesProperty.Collection;
                if (references == null)
                {
                    System.Diagnostics.Debug.WriteLine("⚠ References collection is null. Cannot add netstandard reference.");
                    return;
                }

                // Check if netstandard is already referenced
                string netstandardAssemblyName = "netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51";
                bool alreadyExists = references.Any(item =>
                {
                    object assemblyRef = item.GetCurrentValue();
                    if (assemblyRef != null)
                    {
                        PropertyInfo nameProperty = assemblyRef.GetType().GetProperty("AssemblyName");
                        if (nameProperty != null)
                        {
                            object value = nameProperty.GetValue(assemblyRef);
                            string name = value?.ToString();
                            return name != null && (name == netstandardAssemblyName || name.StartsWith("netstandard,"));
                        }
                    }
                    return false;
                });

                if (alreadyExists)
                {
                    System.Diagnostics.Debug.WriteLine("✓ netstandard reference already exists in workflow");
                    return;
                }

                // Create AssemblyReference type using reflection
                Type assemblyReferenceType = Type.GetType("System.Activities.Presentation.View.AssemblyReference, System.Activities.Presentation");
                if (assemblyReferenceType == null)
                {
                    CustomWfDesigner.GetInstance().Log("Failed to find AssemblyReference type", (int)RpaCommon.Enums.LogLevel.Warn);
                    return;
                }

                // Create new AssemblyReference instance
                object assemblyReference = Activator.CreateInstance(assemblyReferenceType);
                PropertyInfo assemblyNameProperty = assemblyReferenceType.GetProperty("AssemblyName");
                if (assemblyNameProperty != null)
                {
                    // Create AssemblyName object
                    AssemblyName netstandardName = new AssemblyName(netstandardAssemblyName);
                    assemblyNameProperty.SetValue(assemblyReference, netstandardName);

                    // Add to collection
                    _ = references.Add(assemblyReference);

                    System.Diagnostics.Debug.WriteLine("✓ Successfully added netstandard reference to workflow");
                    CustomWfDesigner.GetInstance().Log("Added netstandard reference to workflow", (int)RpaCommon.Enums.LogLevel.Trace);
                }
            }
            catch (Exception ex)
            {
                CustomWfDesigner.GetInstance().Log($"Failed to add netstandard reference: {ex}", (int)RpaCommon.Enums.LogLevel.Warn);
                System.Diagnostics.Debug.WriteLine($"Failed to add netstandard reference: {ex}");
            }
        }

        private class BreakpointData
        {
            public int StartLine { get; set; }
            public int StartColumn { get; set; }
            public int EndLine { get; set; }
            public int EndColumn { get; set; }
        }
    }
}
