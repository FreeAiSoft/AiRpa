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

### B.1. Замер открытия документа (`OpenDocumentTimer`)
Добавить замер этапов открытия документа по аналогии со `StartupTimer`: `[OpenDocument]`
метки вокруг `LoadActivityToDesigner`, веток загрузки, `EnsureDependencies`, `Load`,
финализаций и `AddDocument`. Без цифр «до/после» ускорение нельзя подтвердить.

### B.2. Скелет вкладки + кольцо для всех путей
Сейчас скелет с кольцом есть только в package-aware ветке. Распространить подход на все ветки:
вкладка (заголовок + кольцо прогресса) создаётся сразу, а `View` дизайнера подключается после
загрузки. Синхронные ветки (штатная и loose-без-пакетов) держат UI-поток до полной загрузки —
это и есть основная причина «замерзания» при открытии.

### B.3. Фоновая подготовка документа
Вынести из UI-потока: чтение XAML-текста, десериализацию/прогрев типов, `EnsureDependencies`.
На UI-потоке оставить только то, что требует WPF/WF-потока: `Text + Load`/привязка `View`
и финализации, зависящие от визуального дерева. Package-aware ветка уже делает половину
(фоновая подготовка зависимостей) — обобщить на чтение и парсинг XAML.

### B.4. Отложить финализации на первый кадр вкладки
`FinalizeAfterLoad` делает `SetCurrentWorkflowFile`, `LoadBreakpoints`, `SetVariablesStyle`,
`InitializeVariableDesignerTracking` и (для файлов вне проекта) `SaveAfterLoad`. Часть из них
не нужна до первого рендера вкладки — перенести на `DispatcherPriority.ApplicationIdle` /
`Loaded`, а запись `SaveAfterLoad` — в фон.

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

## 5. Критерии приёмки

- Каркас главного окна виден не позже текущих ~1.2 с; интерактивность не блокируется
  `InitializeControls` более чем на ~200 мс после показа каркаса.
- Открытие вкладки WF-дизайнера: вкладка с кольцом появляется сразу; UI-поток не замирает
  дольше ~100 мс на одну вкладку; содержимое подключается после фоновой подготовки.
- Повторное открытие уже открытого файла — мгновенная активация без повторной загрузки.
- Замеры фиксируются в `log.txt` (`[Startup]` и `[OpenDocument]`), по ним видно улучшение
  «до/после».

## 6. Тестовое покрытие

Что нельзя проверить прогоном — фиксируется стражами по исходникам. Полный перечень —
см. `Performance_Test_Coverage_Plan.md`.

Ключевые существующие стражи: `StartupPerformanceGuardTests`, `NuGetStartupLazinessTests`,
`PaletteDiskCacheTests`, `DesignerDependencyLoadingTests`.

## 7. Открытые вопросы / решения

- **Компиляция C#-выражений при открытии** (`CompileExpressions = true`) — дорогая. Проверить,
  можно ли отложить валидацию выражений до первого кадра/первого редактирования, не ломая
  дизайнер и валидацию.
- **`SaveAfterLoad`** для файлов вне проекта — оставить ли нормализацию при открытии вообще
  или делать её фоновой/отложенной.
- **Методология замера** — принять `OpenDocumentTimer` как единый формат меток открытия
  документа (аналогично `[Startup]`).
