# План интеграции AgentToolkit в студию (AiRpaStudio) — редакция 2

> Статус: план правок. Код не изменён.
> Целевой репозиторий: `C:\Users\Maxxx\source\repos\AI-RPA` (решение `AiRpa.sln`).
> Тулкит: `C:\Users\Maxxx\source\repos\AgentToolkit` (пакеты `AgentToolkit` и `AgentToolkit.Wpf`).

---

## 0. Уточнения к прошлой редакции

1. **Целевой проект — `AiRpaStudio`, а не демо `RpaStudio`.**
   В репозитории `AI-RPA` нет файла `RpaStudio.csproj`. Старый (non-SDK) проект,
   который нужно перевести на `PackageReference`, — это
   `AiRpaStudio\AiRpaStudio.csproj` (формат `packages.config`, жёсткие `HintPath`
   на `..\packages\...`).

2. **Чат в студии уже есть, и он уже частично на тулките.**
   Существующий чат — проект `RPA.Chat`:
   - `RPA.Chat\Views\ChatHostView.xaml(.cs)` — тонкая обёртка, которая вручную
     собирает `AgentTabControl` + `ChatControl` + `ChatModel` + `SettingsModel`;
   - `RPA.Chat\Services\StudioChatHost.cs` — полная ручная реализация **легаси**
     контракта `Agent.Toolkit.Wpf.Controls.IChatHost` (помечен `[Obsolete]`,
     будет удалён в следующей мажорной версии тулкита).
   Задача — заменить этот легаси-путь на рекомендуемый тулкитом: `AgentChatControl`
   (drop-in фасад) + `ChatHostBase` + `IChatHostActions` + `IAgentRuntimeProvider`.

3. `RPA.Chat` уже SDK-style и уже на `PackageReference` — его мигрировать не нужно.
   Миграции пакетов требует только главный проект студии `AiRpaStudio.csproj`.

---

## 1. Текущее состояние (факты)

### 1.1 Пакеты

- `nuget.config` уже настроен: `nuget.org` + локальный feed
  `C:\Users\Maxxx\source\repos\AgentToolkit\feed` + `AI-RPA\nuget_local`.
  Source-mapping уже направляет `AgentToolkit`/`AgentToolkit.Wpf` в локальный feed.
- `Directory.Build.props` задаёт `AgentToolkitVersion = 1.*`.
- `RPA.Chat\RPA.Chat.csproj` (SDK, `net48`, `PackageReference`) ссылается на
  `AgentToolkit`/`AgentToolkit.Wpf` версии `$(AgentToolkitVersion)`.
- `AiRpaStudio\AiRpaStudio.csproj` (non-SDK, `net48`, `packages.config`) ссылается на
  `AgentToolkit 1.24.0.1` и `AgentToolkit.Wpf 1.24.0.1` через `HintPath`, а также на
  ~80 транзитивных пакетов через `HintPath`.

### 1.2 Чат

- `MainView` (`AiRpaStudio\Views\MainView.xaml.cs`) держит поле
  `private Chat.Views.ChatHostView chatPanel;`, создаёт его в `InitializeControls()`
  и кладёт в правый док AvalonDock как `LayoutAnchorable` с `ContentId = "Chat"`.
- `ChatHostView` вручную:
  - создаёт `ChatSettingsStore` / `ChatSecretsStore` / `ChatHistoryStore` / `UiStateStore`;
  - создаёт `ChatModel` и `StudioChatHost(_model, _settings, _settingsStore)`;
  - создаёт `AgentTabControl`, берёт `_chatControl = _mainTabs.ChatPanel`,
    выставляет `DataContext`, `Host`, `Settings`, `SettingsPersistence`;
  - создаёт `SettingsModel` + `SettingsPanelViewModel` для вкладки Settings;
  - подключает слоты ввода текста, документации, вопросов, автоскролл.
- `StudioChatHost : IChatHost` (~800 строк) вручную реализует и цикл, и доменные
  действия (commit, build errors, create robot, rebuild tools, start/open/remove
  conversation, compaction, docs, вопросы, RPA-инструменты через `AgentToolFactory`
  и `ChatEnvironment`).

### 1.3 Тема и окружение (уже сделано корректно)

- Тема уже ведётся через `AgentThemeManager.SetMode(AgentThemeMode.Auto)` +
  `AgentThemeManager.Apply(...)`; студия пересобирает `Studio.*` в
  `ApplyStudioAndToolkitTheme` до применения `Theme.*`.
- `ChatEnvironment.*` уже заполняется в `MainView.InitializeControls`:
  `SolutionPathProvider`, `ActivityCatalog`, `WorkflowOutline`, `WorkflowEditing`,
  `WorkflowXamlGate`, `WorkflowMcpBridge`, `ActivityPaletteNotifier`, `WorkflowRun`.

### 1.4 Стражи интеграции (тесты)

Тесты-стражи кодируют **текущий** промежуточный сценарий и после замены чата
должны быть обновлены:

- `AiRpaStudio.Tests\ChatIntegrationGuardTests.cs` — проверяет `StudioChatHost : IChatHost`,
  `new ChatHostView()`, `private Chat.Views.ChatHostView chatPanel` и т. п.
- `AiRpaStudio.Tests\StudioScrollBarTests.cs` — всё ещё ссылается на
  `RPA.Chat\Views\ChatPanel.xaml` (файл уже удалён).
- `AiRpaStudio.Tests\ChatToolkitThemeIsolationTests.cs`,
  `ThemeAcceptanceTests.cs`, `ThemeApiGuardTests.cs` — ссылаются на
  `ChatHostView` / `chatPanel.ThemeApplying`.

---

## 2. Целевая архитектура

Перейти с легаси-пути на тулкитовый drop-in:

```
MainView (AvalonDock, ContentId = "Chat")
   └── AgentChatControl  (Agent.Toolkit.Wpf.Controls)
          ├── ChatPanel   = ChatControl
          ├── SettingsPanel = SettingsControl
          ├── Host        = StudioChatHost : ChatHostBase   (IChatHostSession)
          ├── HostActions = StudioChatHostActions : IChatHostActions
          ├── RuntimeProvider = StudioRuntimeProvider : IAgentRuntimeProvider
          ├── RegisterTools = регистрация RPA-инструментов (AgentToolFactory)
          ├── HistoryStore / Logger / AppDataDirectory / ... = швы студии
          └── CheckpointIntegration = (опционально) ICheckpointHostIntegration
```

Ключевые точки из тулкита:

- `ChatHostBase` — абстрактный базовый класс, который **сам владеет циклом** через
  `ChatAgentSession` и реализует `IChatHostSession`. Хост обязан дать только
  `IAgentRuntimeProvider` и `IChatHostActions`.
- `AgentChatControl` — самодостаточный контрол: собирает вкладки Chat/Settings,
  модели, хранилища и хост; каждый шов переопределяется публичным свойством.
- `IChatHostActions` (7 методов) — доменные действия: `OpenCommitControl`,
  `SendBuildErrors`, `OpenCreateRobot`, `OnAgentToolsRebuilt`,
  `ResetCheckpointState`, `RehydrateCheckpointAsync`, `OnConversationRemoved`.
- `IChatHostSession` — шов цикла: `SendChatAsync`, `CancelAgentRun`,
  `ResumeAgentRunAsync`, `IsAgentRunning`, `StartNewChat`, `OpenConversation`,
  `OnConversationRemoved`, `CompactNowAsync`, `RestoreCheckpointAsync`.

---

## 3. Часть A — миграция `AiRpaStudio.csproj` на `PackageReference`

**Цель:** избавиться от `packages.config` и жёстких `HintPath` в главном проекте,
упростить транзитивные зависимости и binding redirects.

**Рекомендуемый (минимальный) путь — A1:**

1. Сделать контрольную точку (commit/бэкап `AiRpaStudio.csproj` + `packages.config`).
2. В Visual Studio: ПКМ по `AiRpaStudio\packages.config` → **Migrate packages.config to PackageReference**.
   NuGet сам:
   - удалит `packages.config`;
   - добавит `<PackageReference>` для каждого пакета с сохранением версий;
   - уберёт `<Reference Include=...><HintPath>..\packages\...</HintPath></Reference>`.
3. Удалить верхний импорт анализатора:
   `<Import Project="..\packages\Microsoft.CodeAnalysis.Analyzers.3.3.3\build\...props" .../>`
   — анализаторы придут как `PrivateAssets=all` через `PackageReference`.
4. Привести версию тулкита к общему свойству:
   - заменить `AgentToolkit 1.24.0.1` и `AgentToolkit.Wpf 1.24.0.1` на
     `Version="$(AgentToolkitVersion)"` (согласовано с `RPA.Chat` и `Directory.Build.props`).
5. Оставить `AutoGenerateBindingRedirects=true` (уже стоит) — с `PackageReference`
   на `net48` редиректы генерируются автоматически.
6. Проверить, что `nuget.config` резолвит `AgentToolkit`/`AgentToolkit.Wpf` из
   локального feed (source-mapping уже настроен — ничего менять не нужно).
7. Пересобрать `AiRpa.sln` (Debug + Release), прогнать тесты.

**Опциональный (более чистый) путь — A2:**

Полная миграция на SDK-style по образцу `RPA.Chat`:

```xml
<Project Sdk="Microsoft.NET.Sdk.WindowsDesktop">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <UseWPF>true</UseWPF>
    ...
  </PropertyGroup>
  ...
</Project>
```

Плюсы: единый стиль с `RPA.Chat`, автоматические транзитивные зависимости и
редиректы. Минусы: риск регрессий на большой WPF-сборке (ApplicationDefinition,
app.manifest, ProjectTypeGuids, x64/AnyCPU-конфигурации). Поэтому A2 — отдельным
этапом после стабилизации A1.

---

## 4. Часть B — замена чата на тулкит

### 4.1 Разделить `StudioChatHost` на новые контракты

Сейчас `StudioChatHost : IChatHost` делает всё. Разделяем:

1. **`StudioChatHostActions : IChatHostActions`** (новый файл, `RPA.Chat\Services\StudioChatHostActions.cs`):
   - `OpenCommitControl()` — показать панель коммита (логика из текущего `OpenCommitControl`);
   - `SendBuildErrors()` — отдать ошибки сборки в чат;
   - `OpenCreateRobot()` — открыть диалог создания робота;
   - `OnAgentToolsRebuilt()` — уведомление о пересборке раннера;
   - `ResetCheckpointState()` — сброс состояния чекпоинтов при новом чате;
   - `RehydrateCheckpointAsync(string conversationId)` — восстановление метаданных чекпоинтов;
   - `OnConversationRemoved()` — сброс состояния при закрытии диалога.

2. **`StudioRuntimeProvider : IAgentRuntimeProvider`** (новый файл, `RPA.Chat\Services\StudioRuntimeProvider.cs`)
   либо `SettingsRuntimeProvider` + `AgentChatControl.RegisterTools`:
   - `CreateRunner()` — собирает `AgentRunner` (провайдер из `SettingsData`, реестр
     инструментов, бюджет, права, промпты);
   - сюда переносится регистрация RPA-инструментов, сейчас живущая в
     `StudioChatHost.RebuildAgentTools()` / `AgentToolFactory`;
   - `Budget`, `CompactSystemPrompt` — из текущей логики `StudioChatHost`.

3. **`StudioChatHost` → `StudioChatHost : ChatHostBase`**:
   ```csharp
   public sealed class StudioChatHost : ChatHostBase
   {
       public StudioChatHost(
           ChatModel model,
           IAgentRuntimeProvider runtimeProvider,
           IAgentLogger logger = null,
           ICheckpointHostIntegration checkpointIntegration = null)
           : base(model, runtimeProvider, logger, checkpointIntegration) { }

       protected override IChatHostActions HostActions => _actions; // StudioChatHostActions
   }
   ```
   Цикл (`SendChatAsync`, `CancelAgentRun`, `ResumeAgentRunAsync`, `CompactNowAsync`,
   `StartNewChat`, `OpenConversation`, `OnConversationRemoved`) больше не пишется
   вручную — он наследуется от `ChatHostBase`/`ChatAgentSession`.

   > ⚠️ Требует проверки: текущий `StudioChatHost.SendChatAsync` использует
   > `ChatReasoningSegmentBinder` для стриминга reasoning-сегментов. Нужно убедиться,
   > что `ChatAgentSession` (внутри `ChatHostBase`) уже корректно стримит reasoning,
   > иначе перенести/адаптировать эту логику в `IAgentRuntimeProvider`/сессию.
   > Это основной риск потери поведенческого паритета.

### 4.2 Заменить `ChatHostView` на `AgentChatControl`

`ChatHostView` перестаёт быть ручной сборкой `AgentTabControl`; вместо него
используется drop-in `AgentChatControl`.

**Вариант B1 (рекомендуемый, минимальная переделка `MainView`):**

`MainView` создаёт и настраивает `AgentChatControl` напрямую:

```csharp
private Agent.Toolkit.Wpf.Controls.AgentChatControl chatPanel; // тип меняется
```

В `InitializeControls()`:

```csharp
chatPanel = new AgentChatControl
{
    AppDataDirectory = <app-data студии>,          // или сохранить текущие ChatPaths
    HistoryStore = new ChatHistoryStore(),          // существующий стор
    Logger = ChatLogLogger.Instance,
    RuntimeProvider = new StudioRuntimeProvider(...),
    HostActions = new StudioChatHostActions(...),
    Host = new StudioChatHost(chatPanel.Model, ..., ...), // если нужен кастомный цикл
    RegisterTools = registry => AgentToolFactory.Register(registry, ...), // если инструменты не в RuntimeProvider
    CheckpointIntegration = new StudioCheckpointIntegration(), // опционально
    LogFilePathResolver = () => LogPaths.ResolveLogFile(),
};
chatPanel.Run();
```

- Шов `Host` (`IChatHostSession`) отдаёт `StudioChatHost` (который теперь
  `ChatHostBase`); если кастомный цикл не нужен, можно оставить `Host = null`
  (встроенный standalone-хост) и задать только `HostActions` + `RuntimeProvider`.
- `ChatEnvironment.*` остаётся заполняться в `MainView`, как сейчас.

**Вариант B2 (тонкий адаптер, если хочется меньше трогать `MainView`):**

Оставить файл `ChatHostView`, но внутри вместо ручной сборки `AgentTabControl`
разместить `AgentChatControl` и пробросить швы. Внешний API
(`Theme`, `IsDarkTheme`, `ThemeApplying`, `ThemeChanged`, `SendPromptAsync`)
сохраняется для совместимости со стражами и привязками `MainView`.

### 4.3 Адаптировать `MainView` (тема и отправка промпта)

Текущие точки, которые завязаны на `ChatHostView`:

- `chatPanel.ThemeApplying = ApplyStudioAndToolkitTheme;`
- `chatPanel.ThemeChanged += OnChatThemeChanged;`
- `ApplyStudioAndToolkitTheme(chatPanel.Theme);`
- `ThemeToggleButton.SetBinding(..., nameof(ChatHostView.IsDarkTheme))` с `Source = chatPanel`.
- `await chatPanel.SendPromptAsync(prompt);` — отправка ошибки дизайнера в чат.

После замены:

- Тему продолжает вести студия: `AgentThemeManager.SetMode(AgentThemeMode.Auto)` +
  `AgentThemeManager.Apply(...)` (остаётся). `AgentChatControl` по умолчанию использует
  `AgentThemeManager.Service`, поэтому чат перекрашивается сам.
- Источник `IsDarkTheme`/`Theme` для тумблера выносится либо в `MainViewModel`/небольшой
  `StudioThemeState`, либо берётся из `chatPanel.SettingsModel`/`SettingsPanel`.
- Отправка промпта: `await chatPanel.Host.SendChatAsync(prompt, Array.Empty<ChatAttachment>());`
  (или метод-обёртка). `ActivateChatPanel()` и `ContentId = "Chat"` остаются.

### 4.4 Убрать ставшие ненужными артефакты (после миграции)

- `RPA.Chat\Views\ChatHostView.xaml(.cs)` — удалить или переписать под B2.
- `RPA.Chat\Themes\AgentToolkitIsolation.xaml` — проверить, нужна ли изоляция
  неявных стилей MaterialDesign для `AgentChatControl` (вероятно, нужна, но уже
  должна подключаться самим контролом или через ресурсы студии).
- `StudioChatHost` — убрать ручные реализации цикла и легаси-методов
  (`ShowDocsIndex`, `RequestMemoryUpdate`, `RebuildAgentTools` в старом смысле).

---

## 5. Часть C — обновление стражей интеграции и тестов

После замены чата тесты-стражи должны описывать **новый** целевой сценарий:

- `ChatIntegrationGuardTests`:
  - `MainView_UsesChatHostView_NotChatPanel` → заменить на проверку, что в док
    кладётся `AgentChatControl` (а не `ChatHostView` и не старый `ChatPanel`);
  - `StudioChatHost_ImplementsIChatHost` → заменить на `class StudioChatHost : ChatHostBase`
    и наличие `protected override IChatHostActions HostActions`;
  - `StudioChatHost_BindsReasoningSegmentsThroughBinder` → адаптировать под новое
    место reasoning-логики (или удалить, если её забирает `ChatAgentSession`);
  - `RpaChat_DoesNotImplementToolkitMicrophoneContract` → сохранить (голос остаётся
    внешним, RPA.Chat не должен реализовывать `IMicrophoneRecorder`);
  - `ChatHostView_WiresSettingsPanelWithSettingsModelAndAutoTheme` → заменить на
    проверку швов `AgentChatControl` (SettingsStore/ThemeService/Auto-режим).
- `StudioScrollBarTests` — убрать/перенацелить проверки, ссылающиеся на удалённый
  `RPA.Chat\Views\ChatPanel.xaml`.
- `ChatToolkitThemeIsolationTests`, `ThemeAcceptanceTests`, `ThemeApiGuardTests` —
  обновить ссылки с `ChatHostView`/`chatPanel.ThemeApplying` на новый источник темы.

---

## 6. Что остаётся без изменений (уже корректно)

- `nuget.config` и source-mapping локального feed.
- `Directory.Build.props` (`AgentToolkitVersion = 1.*`).
- Заполнение `ChatEnvironment.*` в `MainView`.
- Управление темой через `AgentThemeManager` (`SetMode(Auto)` + `Apply`).
- `RPA.Chat` как SDK-style проект (уже на `PackageReference`).
- RPA-инструменты в `RPA.Chat\Services\AgentTools\AgentToolFactory.cs` (меняется
  только точка их регистрации — в рантайм-провайдер/`RegisterTools`).

---

## 7. Риски

1. **Потеря поведенческого паритета при переходе на `ChatHostBase`.**
   `StudioChatHost` сейчас вручную реализует стриминг/reasoning/compaction/вопросы.
   `ChatAgentSession` должен покрыть цикл; reasoning-специфику (binder) нужно
   верифицировать и, при необходимости, перенести в `IAgentRuntimeProvider`/сессию.

2. **Миграция пакетов большого non-SDK проекта.**
   ~80 пакетов, анализаторы Roslyn, x64/AnyCPU-конфигурации, app.manifest.
   Минимизировать риск: сначала A1 (PackageReference без смены формата проекта),
   затем опционально A2 (SDK-style).

3. **Версия `AgentToolkit` в главном проекте.**
   Сейчас главный проект прибит к `1.24.0.1`, а `RPA.Chat` — на `$(AgentToolkitVersion)=1.*`.
   После миграции важно свести к единому свойству, иначе возможен дубль сборок
   разных версий в выходной папке.

4. **WebView2.** `AgentToolkit.Wpf` зависит от `Microsoft.Web.WebView2`
   (рендеринг Mermaid). Нужен установленный WebView2 Runtime и копирование
   `WebView2Loader.dll` в output (в `RPA.Chat` это уже делается MSBuild-target'ом).

5. **Изоляция стилей MaterialDesign.** Неявные стили студии могут «продавить»
   тулкит-контролы; проверить, что изоляция (`AgentToolkitIsolation.xaml` или
   аналог) применяется и к `AgentChatControl`.

6. **Тесты-стражи.** Они написаны как проверка исходников и «упадут», если код
   поменять без их обновления — поэтому правки кода и тестов делаются синхронно.

---

## 8. Порядок внедрения (этапы)

- **Этап 0.** Контрольная точка репозитория; прогнать текущие тесты для baseline.
- **Этап 1 (A1).** Миграция `AiRpaStudio.csproj` на `PackageReference`,
  `$(AgentToolkitVersion)`, удаление `packages.config` и `HintPath`.
  Проверка: сборка `AiRpa.sln` + тесты (без изменения функциональности).
- **Этап 2 (B).** Разделение `StudioChatHost` на `ChatHostBase` +
  `StudioChatHostActions` + `StudioRuntimeProvider`; подключение `AgentChatControl`;
  адаптация `MainView` (тема, отправка промпта, док).
- **Этап 3 (C).** Синхронное обновление стражей и тестов под новую архитектуру.
- **Этап 4.** Удаление ставших ненужными артефактов (`ChatHostView`,
  ручные реализации цикла, ссылки на `ChatPanel.xaml`).
- **Этап 5 (опционально A2).** Полная SDK-style миграция главного проекта.

---

## 9. Проверка

- `AiRpa.sln` собирается в Debug и Release; тесты `AiRpaStudio.Tests` зелёные.
- Студия запускается: дизайнер WF, тулбокс, инспектор, outline, логи работают.
- В доке правее открывается тулкитовый `AgentChatControl` (вкладки Chat/Settings).
- Отправка сообщения проходит через агентский цикл (офлайн-заглушка без API-ключа
  отвечает); иконки/тема рендерятся.
- Тумблер темы переключает студию и чат синхронно (Studio.* затем Theme.*).
- «Отправить ошибку дизайнера» открывает Chat и отправляет промпт.
- История чата сохраняется после рестарта (если подключён персистентный стор).
- После рестарта `OpenConversation`/`StartNewChat`/`OnConversationRemoved` работают
  без ручных реализаций цикла.
