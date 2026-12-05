# План производительности AiRpaStudio: загрузка и открытие документов

> Ранее документ назывался `StartupPerformance_Fix_Plan.md`. Он расширен: к разделу
> «Ускорение загрузки приложения» добавлен раздел «Ускорение открывания документов в редакторе».
> Поэтому документ переименован в `Performance_Fix_Plan.md`. Парный документ по тестам —
> `Performance_Test_Coverage_Plan.md`.

## 1. Цели

1. **Быстрый скелет.** Студия как можно раньше показывает лёгкий каркас главного окна
   (заголовок, докинг-каркас, пустые панели), а тяжёлые панели и данные подтягиваются
   в фоне с индикаторами загрузки (кольца прогресса), а не блокируют UI-поток.
2. **Не блокировать UI-поток.** Дорогие операции (IO, рефлексия, сканирование пакетов,
   парсинг XAML, подготовка зависимостей) выполняются в фоне; на UI-поток возвращается
   только построение визуальных элементов.
3. **Быстрое открытие документов.** Открытие WF-дизайнера, XAML и кода в редакторе должно
   показывать вкладку немедленно (скелет + кольцо прогресса), а содержимое подключать после
   готовности, без «замерзания» студии.

## 2. Метрики и диагностика

- `AiRpaStudio\Logging\StartupTimer.cs` — контрольные точки `[Startup]` с дельтой от предыдущей
  точки и суммарным временем. Пишутся в `log.txt` и, после подъёма панели «Log», в неё же.
- `log.txt` в корне репозитория — эталонный след холодного старта.
- Новое (часть B): `OpenDocumentTimer` — такой же замер этапов открытия документа
  (`[OpenDocument]`), чтобы «ускорение открытия документов» измерялось, а не оценивалось на глаз.

### Эталонные точки холодного старта (из `log.txt`)

| Точка | Дельта | Сумма |
|---|---|---|
| `StartupCore: начало` | +467 ms | 467 ms |
| `MainView: InitializeComponent()` | +349 ms | 1161 ms |
| каркас окна готов | — | 1162 ms |
| `MainView: InitializeControls()` | **+1040 ms** | 2266 ms |
| `MainView: PrepareLayout()` | +80 ms | 2346 ms |
| `Main.Loaded` | — | 2347 ms |
| `MainView: раскладка поднята после первого кадра` | +400 ms | 3580 ms |

Главное узкое место после показа каркаса — `InitializeControls()` на UI-потоке (~1 с).

## 3. Часть A — Ускорение загрузки приложения

Уже реализовано (закреплено стражами `StartupPerformanceGuardTests` и `NuGetStartupLazinessTests`):

### A.0. Каркас окна раньше тяжёлых панелей
Тяжёлая инициализация NuGet-панели и сканирование активностей пакетов откладываются до
`DispatcherPriority.ApplicationIdle`, чтобы окно успело отрисоваться.
- `AiRpaStudio\Views\MainView.xaml.cs` — `OnProjectManagerPropertyChanged`.

### A.1. Быстрый каталог и реестр активностей
Кэши рефлексии (`DescriptorCache`, `LocalizedStringCache`, `ResourceManagerCache`,
`AttributeDataCache`) и дисковый кэш палитры.
- `AiRpaStudio\Core\Generation\ActivityPaletteRegistry.cs`.
- `AiRpaStudio\Core\Generation\PaletteDiskCache.cs` (п. 3.1: холодный старт реестра).

### A.2. Ленивый NuGet
При старте источник не опрашивается: версии и метаданные установленных пакетов считаются
лениво при первом переходе на вкладку Installed/Updates; первичный поиск откладывается до
`NotifyPanelShown`.
- `RPA.NuGet\ViewModels\NuGetPanelViewModel.cs`.

### A.3. Палитра в фоне
Сканирование пакетных активностей (`Assembly.LoadFrom + GetTypes`) и пересборка модели палитры
выполняются через `Task.Run(BuildPaletteModel)`; на UI-потоке — только `BuildControl` + подмена
содержимого. `ToolboxPanel.ShowLoading()` показывает indeterminate-кольцо.
- `AiRpaStudio\Views\MainView.xaml.cs` — `ScanNuGetActivitiesAsync`, `RefreshActivityPaletteAsync`.
- `AiRpaStudio\Controls\ToolboxPanel.xaml(.cs)`.

### A.4. Асинхронная загрузка проекта/сессии
Дерево проекта строится в фоне (`Task.Run(() => ProjectManager.BuildTree(path))`), а
создание/привязка дизайнеров и восстановление вкладок возвращаются на UI-поток через
`OnUiThreadAsync`.
- `AiRpaStudio\Models\Main.cs` — `LoadProjectIntoStudioAsync`, `LoadProjectCore`.

### Остаток работ по части A
- Разобрать `InitializeControls()` (~1 с): определить, что именно внутри занимает время
  (`DesignerMetadata().Register()`, первый синхронный прогон каталога/палитры, `ChatHostView`,
  применение темы) и вынести в фон/на первый кадр то, что не нужно для отрисовки каркаса.
- Рассмотреть отложенный подъём раскладки (`PrepareLayout` + `AttachPreparedLayout`, ~480 ms
  суммарно) — уже отложен до первого кадра, проверить, что десериализация идёт в staging
  `DockingManager` (стражи это фиксируют).

## 4. Часть B — Ускорение открывания документов в редакторе (новое)

### B.0. Текущие пути открытия

Открытие WF-дизайнера — единая точка `LoadActivityToDesignerHelper.LoadActivityToDesigner`
(`AiRpaStudio\Helpers\LoadActivityToDesignerHelper.cs`). Внутри четыре ветки:

1. **Штатный путь** (без loose-реестра и без `packages.config`) — синхронно
   `LoadStandard` (`Text + Load` или `Load(sourceFile)`) на UI-потоке, затем
   `RegenerateMappings` + `FinalizeAfterLoad`.
2. **Loose без пакетов** — синхронно `LooseXamlDesignerLoader.Open` + финализации.
3. **Package-aware** (есть `packages.config`) — `BeginPackageAwareLoad`: `EnsureDependencies`
   в фоне, затем Load на UI-потоке; вкладка при этом показывает кольцо
   (`WorkflowDesignerEx.IsDependencyLoading`).
4. **Уже открытый файл** — второй конструктор не создаётся (`GetDesignerByFile`), выполняется
   только `FinalizeAfterLoad`.

Вкладку добавляет `DocGroupHelper.AddDocument` (`AiRpaStudio\Helpers\DocGroupHelper.cs`):
создаёт `LayoutDocument`, баннер ошибки и `ProgressBar`-кольцо, подписанное на
`IsDependencyLoading`.

Редактор кода/XAML открывается через `MainView`/`Main` (`AddCodeDocumentTab`,
`OpenXamlDesigner`, `OpenCodeDocument`) и переключение «дизайнер ↔ код» через
`DetachDesignerForCodeView` / `TakeReplaceableCodeTab` / `BeginReplaceCodeTab`.

### B.1. Замер открытия документа (`OpenDocumentTimer`) — реализовано
`OpenDocumentTimer` (`AiRpaStudio\Logging\OpenDocumentTimer.cs`) реализован и подключён:
метки `[OpenDocument]` расставлены вокруг `LoadActivityToDesigner` (все ветки), `EnsureDependencies`,
финализаций, `AddDocument`, `CmdOpenInCodeEditor`, `CodeDocument.Load` и `AddCodeDocumentTab`. Осталось снять «до/после».

### B.2. Скелет вкладки + кольцо для всех путей — частично
Вкладка (заголовок + `ProgressBar`-кольцо) создаётся до загрузки для всех путей:
`DocGroupHelper.AddDocument` всегда добавляет `loadingOverlay`, привязанный к
`WorkflowDesignerEx.IsDependencyLoading`. Но `IsDependencyLoading = true` выставляют только
`BeginBackgroundLoad` (путь `DesignerOpenService`/`StudioWorkflowDesignerHost`) и `BeginPackageAwareLoad`; штатная и loose-без-пакетов ветки остаются синхронными. Осталось направить все ветки через фоновый путь (B.3).

### B.3. Фоновая подготовка документа — частично
`BeginBackgroundLoad` уже выносит в фон чтение XAML с диска и `EnsureDependencies`, а на
UI-поток возвращает только `Text + Load`/`LooseXamlDesignerLoader.Open` и финализации.
Но он вызывается только при `loadInBackground: true`, то есть через `DesignerOpenService`
(`StudioWorkflowDesignerHost`). Прямые вызовы `LoadActivityToDesigner` (`TrackHandler`, `ActivityRunner`, загрузка главной активности, `WorkflowNewCSharp`) идут синхронно. Осталось перевести их на `loadInBackground: true`/`OpenOrActivate` и убрать синхронные ветки.

### B.4. Отложить финализации на первый кадр вкладки — частично
`FinalizeAfterLoad(..., deferHeavyWork: true)` уже откладывает `SetCurrentWorkflowFile` и
`LoadBreakpoints` на `DispatcherPriority.ApplicationIdle`, а `SaveAfterLoad` разбивает на
`Flush`/`Text` на UI-потоке и `File.WriteAllText` в фоне (`DeferHeavyFinalization`,
`SaveAfterLoadInBackground`). Это применяется в фоновом пути `BeginBackgroundLoad`; синхронные ветки ещё зовут `FinalizeAfterLoad(deferHeavyWork: false)`. После перевода всех путей на фон убрать их и проверить `SetVariablesStyle`/`InitializeVariableDesignerTracking`.

### B.5. Кэш реестров и зависимостей
`WorkflowTypeRegistry` уже кэшируется на проект (`GetLooseRegistryFor`). Аналогично кэшировать
результат `NuGetActivityPaletteLoader.EnsureDependencies(projectFilePath)` на проект, чтобы
повторное открытие документов того же проекта не перечитывало пакеты заново.

### B.6. Индекс открытых дизайнеров по пути
`GetDesignerByFile` / `GetDesignerByFileIgnoreCase` сейчас ищут линейно по коллекции
`WorkflowDesigners` (с чтением `Context.Items`). Заменить на словарь `LoadedFile -> designer`
(инвалидируется по `WorkflowDesigners.CollectionChanged`) — ускорит и открытие, и активацию.

### B.7. Активация уже открытого документа
`DesignerOpenService.OpenOrActivate` уже не создаёт второй конструктор и активирует вкладку —
оставить как единый путь и для ручного `WorkflowOpen`, и для MCP/агентских вызовов; убедиться,
что повторное открытие мгновенное (без повторной загрузки).

## 5. Часть C — Ускорение открытия редактора кода/XAML (новое)

### C.0. Текущие пути открытия

Редактор кода/XAML открывается через `Main.CmdTryLoadFile` → `Main.CmdOpenInCodeEditor`
(`AiRpaStudio\Models\Main.cs`) для расширений, поддерживаемых `CodeLanguageProvider`
(`.xaml`, `.cs`, `.json`, `.xml`, `.xshd`, `.config`). Внутри:

1. **Повторное открытие** — если код уже открыт, `MainView.ActivateCodeDocument` активирует
   существующую вкладку (без повторного чтения).
2. **Файл открыт в дизайнере** — `designer.Flush()` + `designer.Text` (синхронная сериализация
   XAML-буфера) → `CodeDocument.FromText`, затем замена вкладки (`BeginReplaceDesignerTab` +
   `DetachDesignerForCodeView`).
3. **Файл не открыт** — `CodeDocument.Load(filePath)` = `File.ReadAllText` синхронно на UI-потоке.
4. `OpenCodeDocuments.Add(...)` синхронно поднимает `CollectionChanged` →
   `MainView.AddCodeDocumentTab` (`AiRpaStudio\Views\MainView.xaml.cs`), где на UI-потоке:
   - `new CodeEditorView()` → `InitializeComponent()` (AvalonEdit: `TextEditor`/`TextArea`/`SearchPanel`);
   - `view.LoadDocument(document)` → `editor.Text = Document.Text`, `ApplyLanguage`
     (`StudioEditorTheme.Apply`: первый вызов для языка читает XSHD → `XmlDocument` →
     `HighlightingLoader.Load`; далее кэш) и `RefreshFoldings`
     (`XmlFoldingStrategy.UpdateFoldings` для XAML/XML);
   - создание `LayoutDocument`, binding заголовка, подписки, активация.

В отличие от WF-дизайнера, у редактора кода уже есть метки `[OpenDocument]`, но пока нет
скелета вкладки с кольцом и фоновой подготовки. Чтение файла, сериализация буфера дизайнера
и инициализация AvalonEdit (включая подсветку и свёртку) выполняются синхронно до появления
вкладки — это и есть причина «замерзания» при открытии редактора кода/XAML.

### C.1. Замер открытия редактора кода (`OpenDocumentTimer`) — реализовано
Метки `[OpenDocument]` уже расставлены в `CmdOpenInCodeEditor`, `CodeDocument.Load` и
`MainView.AddCodeDocumentTab` на этапах чтения, сериализации дизайнера и инициализации
редактора. Дизайнер и редактор кода измеряются одним форматом; осталось снять «до/после».


### C.2. Скелет вкладки + кольцо для редактора кода
Создавать вкладку (заголовок + `ProgressBar`-кольцо, как в package-aware ветке дизайнера) сразу,
а `CodeEditorView` и его содержимое подключать после готовности. Сейчас `AddCodeDocumentTab`
создаёт и наполняет `CodeEditorView` до добавления вкладки в `docGroup`.

### C.3. Фоновая подготовка содержимого
Вынести из UI-потока: `File.ReadAllText` (в `CodeDocument.Load`), сериализацию
`designer.Flush()`/`designer.Text` при переключении «дизайнер → код». На UI-потоке оставить
только то, что требует WPF-потока: создание `CodeEditorView` и установку `editor.Text`/темы после
фонового получения текста. Для крупных файлов `editor.Text = ...` и первый расчёт свёртки также
тяжёлые — рассмотреть перенос первой свёртки (не подсветки) на первый кадр вкладки.

### C.4. Отложить подсветку/свёртку до первого кадра
`ApplyLanguage` → `StudioEditorTheme.Apply` (первый прогон читает XSHD) и `RefreshFoldings`
(`UpdateFoldings`) сейчас выполняются до первого рендера. Подсветку оставить немедленной, а
первую свёртку перенести на `DispatcherPriority.ApplicationIdle`/`Loaded` вкладки, чтобы не
задерживать появление вкладки.

### C.5. Кэш подсветки уже есть — проверить hot-path
`StudioEditorTheme.GetDefinition` кэширует по ключу «язык|тема», `CodeLanguageProvider.GetLanguageForExtension`
дёшев. Убедиться, что первое открытие документа не повторяет дорогую загрузку XSHD повторно
(кэш заполняется один раз при первом `Apply`), и что повторное открытие того же языка мгновенно.

### C.6. Переиспользование открытого редактора
Повторное открытие уже открытого кода идёт через `ActivateCodeDocument` — закрепить как единый
путь и убедиться, что не происходит повторного `CodeDocument.Load`/`AddCodeDocumentTab`.

### C.7. Переключение «дизайнер ↔ код» без лишней сериализации
`OpenXamlDesigner` (код → дизайнер) и `CmdOpenInCodeEditor` (дизайнер → код) уже переиспользуют
ту же вкладку (`BeginReplaceCodeTab`/`BeginReplaceDesignerTab`). Убедиться, что перенос буфера
(`designer.Text`) не сериализует дизайнер повторно и не блокирует UI-поток.

## 6. Критерии приёмки

- Каркас главного окна виден не позже текущих ~1.2 с; интерактивность не блокируется
  `InitializeControls` более чем на ~200 мс после показа каркаса.
- Открытие вкладки WF-дизайнера: вкладка с кольцом появляется сразу; UI-поток не замирает
  дольше ~100 мс на одну вкладку; содержимое подключается после фоновой подготовки.
- Повторное открытие уже открытого файла — мгновенная активация без повторной загрузки.
- Открытие редактора кода/XAML: вкладка появляется сразу; чтение файла с диска и сериализация
  буфера дизайнера не выполняются синхронно на UI-потоке; UI-поток не замирает дольше ~100 мс
  на одну вкладку.
- Замеры фиксируются в `log.txt` (`[Startup]` и `[OpenDocument]`), по ним видно улучшение
  «до/после».

## 7. Тестовое покрытие

Что нельзя проверить прогоном — фиксируется стражами по исходникам. Полный перечень —
см. `Performance_Test_Coverage_Plan.md`.

Ключевые существующие стражи: `StartupPerformanceGuardTests`, `NuGetStartupLazinessTests`,
`PaletteDiskCacheTests`, `DesignerDependencyLoadingTests`.

## 8. Открытые вопросы / решения

- **Компиляция C#-выражений при открытии** (`CompileExpressions = true`) — дорогая. Проверить,
  можно ли отложить валидацию выражений до первого кадра/первого редактирования, не ломая
  дизайнер и валидацию.
- **`SaveAfterLoad`** для файлов вне проекта — оставить ли нормализацию при открытии вообще
  или делать её фоновой/отложенной.
- **Методология замера** — принять `OpenDocumentTimer` как единый формат меток открытия
  документа (аналогично `[Startup]`).

## 9. Статус и порядок работ

### 9.1. Сводный статус

| Пункт | Статус | Что осталось |
|---|---|---|
| A.0–A.4 — быстрый скелет, кэши рефлексии, ленивый NuGet, палитра в фоне, асинхронный проект | ✅ готово | закреплено стражами `StartupPerformanceGuardTests`, `NuGetStartupLazinessTests`, `PaletteDiskCacheTests` |
| A: разбор `InitializeControls()` (~1 с) | 🔲 осталось | профилировать, вынести тяжёлое за первый кадр/в фон |
| A: отложенный подъём раскладки (`PrepareLayout`/`AttachPreparedLayout`) | 🔲 проверить | убедиться, что десериализация идёт в staging `DockingManager` |
| B.1 `OpenDocumentTimer` | ✅ готово | снять цифры «до/после» |
| B.2 скелет вкладки + кольцо для всех путей | 🟡 частично | направить все ветки на фоновый путь |
| B.3 фоновая подготовка документа | 🟡 частично | перевести прямые вызовы `LoadActivityToDesigner` на `loadInBackground: true`/`OpenOrActivate` |
| B.4 отложенные финализации | 🟡 частично | убрать синхронные ветки, проверить `SetVariablesStyle`/`InitializeVariableDesignerTracking` |
| B.5 кэш `EnsureDependencies` на проект | 🔲 осталось | кэш в `NuGetActivityPaletteLoader`, сброс при смене проекта |
| B.6 индекс дизайнеров по пути | 🔲 осталось | словарь `LoadedFile -> designer` вместо линейного обхода |
| B.7 `OpenOrActivate` — единый путь открытия/активации | ✅ готово | — |
| C.1 `OpenDocumentTimer` для редактора кода | ✅ готово | снять цифры «до/после» |
| C.2 скелет вкладки + кольцо редактора кода | 🔲 осталось | реструктурировать `MainView.AddCodeDocumentTab` |
| C.3 фоновая подготовка содержимого | 🔲 осталось | `File.ReadAllText`/`designer.Flush`/`designer.Text` в фон |
| C.4 отложенная свёртка | 🔲 осталось | `RefreshFoldings`/`UpdateFoldings` на `ApplicationIdle`/`Loaded` |
| C.5 кэш подсветки | 🔲 проверить | hot-path первого и повторного открытия языка |
| C.6 переиспользование открытого редактора | ✅ готово | `ActivateCodeDocument` без повторного чтения |
| C.7 переключение «дизайнер ↔ код» | 🟡 частично | проверить отсутствие повторной сериализации буфера |

### 9.2. Порядок работ

**P0 — WF-дизайнер (закрыть «замерзание» при открытии):**

1. Перевести все прямые вызовы `LoadActivityToDesignerHelper.LoadActivityToDesigner` на
   `loadInBackground: true` либо на `DesignerOpenService.OpenOrActivate`, чтобы единый
   `BeginBackgroundLoad` обслуживал штатный, loose- и package-aware пути. Файлы:
   `AiRpaStudio\Helpers\TrackHandler.cs`, `AiRpaStudio\Core\ActivityRunner.cs`,
   `AiRpaStudio\Core\CustomWfDesigner.cs` (`WorkflowNewCSharp`, загрузка главной активности).
   Страж: зафиксировать, что все вызовы идут через фоновый путь.
2. Добавить кэш результата `NuGetActivityPaletteLoader.EnsureDependencies(projectFilePath)`
   на проект (аналог `GetLooseRegistryFor`), сбрасывать при смене проекта. Файл:
   `AiRpaStudio\Core\Workflow\NuGetActivityPaletteLoader.cs`. Страж: повторный вызов для того
   же проекта не выполняется.
3. Заменить линейный `GetDesignerByFile`/`GetDesignerByFileIgnoreCase` в `CustomWfDesigner`
   на словарь `LoadedFile -> designer`, инвалидируемый по
   `WorkflowDesigners.CollectionChanged`. Страж: горячий путь не содержит `FirstOrDefault`
   по коллекции дизайнеров.
4. Снять `[OpenDocument]`-замеры «до/после» из `log.txt` и зафиксировать их в разделе 2.

**P1 — редактор кода/XAML:**

5. Реструктурировать `MainView.AddCodeDocumentTab`: сначала вкладка (заголовок + кольцо),
   затем фоновое получение текста и подключение `CodeEditorView`. Файл:
   `AiRpaStudio\Views\MainView.xaml.cs`. Страж: `CodeEditorView` не создаётся до добавления
   вкладки.
6. Вынести `File.ReadAllText` (в `CodeDocument.Load`) и сериализацию
   `designer.Flush()`/`designer.Text` (в `CmdOpenInCodeEditor`) в фон; на UI-потоке —
   только `CodeDocument.FromText`, создание вкладки и `editor.Text`/тема. Файлы:
   `AiRpaStudio\Models\CodeDocument.cs`, `AiRpaStudio\Models\Main.cs`.
7. Перенести первый расчёт свёртки (`RefreshFoldings`/`XmlFoldingStrategy.UpdateFoldings`)
   на `DispatcherPriority.ApplicationIdle`/`Loaded` вкладки; подсветку оставить немедленной.
8. Проверить кэш подсветки (`StudioEditorTheme.GetDefinition`) и повторное открытие того же
   языка: XSHD загружается один раз.

**P2 — старт студии:**

9. Профилировать `MainView.InitializeControls()` (~1 с) и вынести за первый кадр/в фон всё,
   что не нужно для отрисовки каркаса (`DesignerMetadata().Register()`, первый синхронный
   прогон каталога/палитры, `ChatHostView`, тема).
10. Проверить отложенный подъём раскладки: `PrepareLayout()` читает и десериализует в
    staging `DockingManager`, `AttachPreparedLayout()` поднимает её после первого кадра.

### 9.3. Чек-лист готовности

- [ ] Все пути открытия WF-дизайнера проходят через `BeginBackgroundLoad` (кольцо
      `IsDependencyLoading` видно при каждой загрузке).
- [ ] `EnsureDependencies` не выполняется повторно для уже подготовленного проекта.
- [ ] `GetDesignerByFile*` не обходит коллекцию `WorkflowDesigners` линейно.
- [ ] Вкладка редактора кода/XAML появляется до чтения файла и инициализации AvalonEdit.
- [ ] `log.txt` содержит `[OpenDocument]`-метки «до/после» для обеих веток.
- [ ] Стражи из `Performance_Test_Coverage_Plan.md` добавлены и проходят.
