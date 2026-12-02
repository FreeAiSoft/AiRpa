# План тестового покрытия производительности AiRpaStudio

> Ранее документ назывался `StartupPerformance_Test_Coverage_Plan.md`. Переименован вместе с
> планом исправлений (`Performance_Fix_Plan.md`), куда добавлена часть B «Ускорение открывания
> документов в редакторе».

## Идея

Производительность запуска и открытия документов сложно проверить прогоном (зависит от машины,
диска, пакетов). Поэтому «нельзя вернуть синхронную работу» фиксируется стражами по тексту
исходников: если кто-то снимает фоновый `Task.Run`, возвращает синхронную пересборку палитры
или запрос обновлений при старте — соответствующий страж обязан упасть.

## Существующие стражи

### `AiRpaStudio.Tests\StartupPerformanceGuardTests.cs`
Фиксирует оптимизации запуска по точкам вызова:
- инициализация NuGet-панели откладывается до `DispatcherPriority.ApplicationIdle`;
- сканирование пакетных активностей — `Task.Run`;
- пересборка палитры — `Task.Run(BuildPaletteModel)`, без синхронного `WFToolboxHelper.Build()`;
- загрузка проекта асинхронна (`LoadProjectIntoStudioAsync`, `Task.Run(ProjectManager.BuildTree)`,
  `OnUiThreadAsync`);
- дисковый кэш палитры прогревается (`registry.PersistDiskCache()`);
- панель сообщает о показе (`NotifyPanelShown`) для отложенного первичного поиска;
- реестр активностей использует кэши рефлексии и не зовёт `GetCustomAttribute<T>` в горячем пути;
- раскладка читается в staging `DockingManager`.

### `AiRpaStudio.Tests\NuGetStartupLazinessTests.cs`
Ленивость NuGet-панели при старте: `LoadProject` не ходит в источник, смена источника до показа
не ищет, `NotifyPanelShown` запускает отложенный поиск ровно один раз.

### `AiRpaStudio.Tests\Generation\PaletteDiskCacheTests.cs`
Ключ, roundtrip, инвалидация и холодный старт реестра палитры.

### `AiRpaStudio.Tests\DesignerDependencyLoadingTests.cs`
Пока загружаются зависимости документа, показывается indeterminate-кольцо MaterialDesign,
управляемое `WorkflowDesignerEx.IsDependencyLoading`.

## Добавить (часть B плана исправлений)

Стражи по открытию документов:

1. **Фоновая подготовка XAML.** В `LoadActivityToDesignerHelper` чтение/парсинг/подготовка
   зависимостей выполняются через `Task.Run`, а на UI-потоке — только `Load`/привязка `View`.
2. **Скелет вкладки до загрузки.** `DocGroupHelper.AddDocument` создаёт вкладку и кольцо до
   завершения загрузки для всех путей (не только package-aware).
3. **`OpenDocumentTimer`.** Метки `[OpenDocument]` пишутся в `log.txt`/панель «Log» на каждом
   этапе открытия документа.
4. **Кэш зависимостей на проект.** `EnsureDependencies` вызывается повторно только после смены
   проекта (аналогично кэшу `WorkflowTypeRegistry`).
5. **Индекс дизайнеров.** `GetDesignerByFile*` используют словарь `LoadedFile -> designer`, а не
   линейный обход `WorkflowDesigners`.
6. **Отложенные финализации.** `LoadBreakpoints`/`SetVariablesStyle`/
   `InitializeVariableDesignerTracking`/`SaveAfterLoad` не выполняются синхронно до первого
   кадра вкладки (там, где они не нужны для отрисовки).

## Добавить (часть C плана исправлений)

Стражи по редактору кода/XAML:

1. **Фоновое чтение файла.** В `CmdOpenInCodeEditor`/`CodeDocument.Load` чтение `File.ReadAllText`
   вынесено через `Task.Run`; на UI-потоке — только создание вкладки и `CodeDocument.FromText`.
2. **Скелет вкладки до содержимого.** `MainView.AddCodeDocumentTab` создаёт вкладку и кольцо до
   создания/наполнения `CodeEditorView` (не только для WF-дизайнера).
3. **`OpenDocumentTimer` для редактора кода.** Метки `[OpenDocument]` пишутся в `CmdOpenInCodeEditor`
   и `AddCodeDocumentTab` на этапах чтения, сериализации дизайнера и инициализации редактора.
4. **Фоновая сериализация дизайнера.** Переключение «дизайнер → код» (`designer.Flush()`/`designer.Text`)
   не выполняется синхронно на UI-потоке до показа вкладки.
5. **Отложенная свёртка.** `RefreshFoldings`/`UpdateFoldings` не выполняется синхронно до первого
   кадра вкладки (там, где свёртка не нужна для отрисовки текста).
6. **Без повторного чтения.** Повторное открытие уже открытого кода идёт через `ActivateCodeDocument`
   без `CodeDocument.Load`/`AddCodeDocumentTab`.
