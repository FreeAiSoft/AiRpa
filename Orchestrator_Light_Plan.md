# План разработки: локальный оркестратор `Rpa.Orchestrator.Light`

## 1. Цель и контекст

Превратить существующий WPF-скелет `Rpa.Orchestrator.Light` (левая навигация + `ContentControl` с заглушками `SectionPlaceholderView`) в работающий **локальный оркестратор**, который:

- запускает роботов **по требованию** (кнопка «Запустить сейчас»);
- запускает роботов **по расписанию** (настраиваемые правила повтора);
- ведёт **журнал** всех запусков, показывает **очередь** и **текущие** прогоны;
- умеет **отменять** запуск;
- переживает перезапуск приложения (очередь, расписания и история сохраняются на диск).

Это локальное однопользовательское приложение (не сервер): один процесс WPF, исполнение роботов — через готовый headless-раннер.

## 2. Что уже есть — переиспользуем, а не пишем заново

| Блок | Где | Как использует оркестратор |
|---|---|---|
| Headless-раннер | `RpaRunner.exe` (`RpaRunner\`) | Запускаем как дочерний процесс; он сам находит/загружает робота, пишет `result.json` и JSON-lines лог |
| Коды возврата раннера | `Rpa.Workflow.Runtime\Runner\RunnerExitCode.cs` | Контракт для статусов прогона: `0` успех, `1` робот упал, `2` неверные аргументы, `3` отменён, `4` таймаут, `5` не загрузился/не прошёл проверку, `6` робот не найден/не собран |
| Итог прогона | `Rpa.Workflow.Runtime\Runner\RunnerOutcome.cs` | Модель `result.json`: `runId`, `status`, `exitCode`, `state`, `outputs`, `error`, `startedAt/finishedAt/durationMs`, источник, пакет |
| Пакет робота | `Rpa.Orchestrator.Contracts` (`robot.zip` + `manifest.json`) | Единица публикации робота для оркестратора; читаем/валидируем пакеты при регистрации робота |
| Формат пакета | `Rpa.Orchestrator.Contracts\Packages\*` | `RobotPackageReader.TryOpen`, `RobotPackageCache`, `RobotPackageManifest` (поля: `id`, `version`, `entryType`, `entryAssembly`, `entryWorkflow`, `arguments`, `contentHash`…) |
| Упаковщик | `RpaPack.exe` / `Rpa.RobotPackaging` | Оркестратор **не собирает** роботов; пакет готовит студия/`RpaPack` |
| Правила запуска процесса | `AiRpaStudio.Tests\Runner\RpaRunnerProcessTests.cs` | Эталонный способ: `ProcessStartInfo` с `UseShellExecute=false`, `CreateNoWindow=true`, перенаправлением stdout/stderr в UTF-8 |

**Ключевое следствие:** оркестратор не собирает и не проектирует роботов — он **управляет запусками**. Запуск = отдельный процесс `RpaRunner.exe` (изоляция, отсутствие UI/ожидания ввода, понятный код возврата).

## 3. Требования

### Функциональные
- **F1. Реестр роботов:** добавить/изменить/удалить робота. Робот = путь к `robot.zip` (рекомендуемый источник) + аргументы по умолчанию + лимит времени.
- **F2. Запуск по требованию:** выбрать робота → при необходимости задать аргументы → «Запустить сейчас».
- **F3. Расписание:** создать/изменить/удалить правило повтора для робота (интервал / ежедневно в N / cron-подобное выражение), включить/выключить, показать «следующий запуск».
- **F4. Очередь:** все запуски (ручные и по расписанию) попадают в FIFO-очередь; ограничение параллельности (по умолчанию 1, настраивается).
- **F5. Текущие прогоны:** список выполняющихся, прошедшее время, отмена.
- **F6. Журнал:** история запусков со статусом, кодом, выходными аргументами, ошибкой, триггером (ручной/расписание), длительностью; фильтр/поиск; детали прогона.
- **F7. Отмена:** остановить выполняющийся прогон.
- **F8. Персистентность:** роботы, расписания, очередь и журнал сохраняются локально и восстанавливаются при старте.

### Нефункциональные
- Локальность: всё на одной машине, без сервера и БД (JSON-файлы).
- UI не замерзает: ожидание процесса асинхронное.
- Совместимость TFM: ядро — `net472`, контракты — `netstandard2.0` (правило `CP-10` / страж `TfmMatrixGuardTests`).
- Никаких новых внешних зависимостей в v1 (только BCL + `Rpa.Orchestrator.Contracts` + `Rpa.Workflow.Runtime`).
- TDD: каждая возможность — сначала падающий тест в `AiRpaStudio.Tests`.

## 4. Архитектурные решения

### 4.1. Разделение на проекты
- **`Rpa.Orchestrator.Core`** — новый `net472` class library **без WPF-зависимостей**: модели, хранилище, планировщик, очередь, обёртка процесса. Подключается тестами.
- **`Rpa.Orchestrator.Light`** — существующий WPF-проект: ViewModels + Views, привязка к Core.

Выбор зафиксирован: ядро выносится в отдельную библиотеку `Rpa.Orchestrator.Core` (TDD-совместимость, отсутствие WPF в ядре).

### 4.2. Запуск робота — через процесс `RpaRunner.exe`
Источник робота в v1 — только `robot.zip` (пакет `Rpa.Orchestrator.Contracts`).

Команда, которую формирует оркестратор:

```
RpaRunner.exe --package <robot.zip> --package-cache <root>
              --args {"InputText":"max"} --run-id <id>
              --out <result.json> --log <run.jsonl> [--timeout N]
```

- Аргументы передаём JSON через `--args` (собственная функция `Quote()` для командной строки, как в `RpaRunnerProcessTests`; юнит-тест на кавычки обязателен).
- После завершения читаем код возврата процесса и парсим `result.json` (модель `RunnerOutcome`).
- Лог прогона (`--log`) сохраняем и показываем «хвост» в деталях.

In-process вызов `WorkflowRunnerHost.Execute` отклонён для v1: процесс даёт изоляцию, штатную отмену/таймаут и идентичное поведение с тем, как роботов запускал бы внешний планировщик.

### 4.3. Планировщик — встроенный, без новых пакетов
- Лёгкая модель `Schedule` + `ScheduleEvaluator` (расчёт следующего запуска) + фоновый цикл (таймер, тик каждые 15–30 с).
- Типы повтора v1: `Every N minutes/hours`, `Daily at HH:mm`, `Weekly (дни недели) HH:mm`, опционально `Cron` (5 полей).
- Пропущенные запуски (пока приложение было закрыто): v1 — пропускаем с отметкой «missed»; «догнать один раз» — опционально.
- Вне v1 (бэклог): Quartz.NET / Windows Task Scheduler — не берём, чтобы не добавлять зависимости.

### 4.4. Очередь и параллельность
- `BlockingCollection<T>`/очередь + диспетчер-воркер с `SemaphoreSlim` (`MaxParallelRuns`, по умолчанию 1).
- Состояние прогона: `Queued → Running → Succeeded|Failed|Cancelled|Timeout|LoadFailed|NotBuilt|BadArguments`.
- Отображение кода `RunnerExitCode` в статус — единая функция `RunStatusMapper` (юнит-тест).

### 4.5. Отмена (v1)
- Завершение процесса робота (убить дерево процессов). Штатная «мягкая» отмена через `CancellationToken` — в v1 не делаем (для подпроцесса требует `GenerateConsoleCtrlEvent`/канал — выносим в бэклог).

### 4.6. Хранение
- Каталог `%LOCALAPPDATA%\RPA\Orchestrator\`:
  - `robots.json`, `schedules.json`, `queue.json`, `runs.json`, `settings.json`.
- JSON через `JavaScriptSerializer` (как в рантайме; резерв — `DataContractJsonSerializer`).
- Атомарная запись: писать во временный файл + `File.Replace`.
- Чтение при старте: отсутствующий файл = пустая коллекция (не ошибка).

### 4.7. UI — MVVM
- Наследуем визуальный стиль скелета (тёмная боковая панель `#111827`, акцент `#2563EB`, светлый контент).
- `NavList` + `ContentControl` остаются; вместо `SectionPlaceholderView` подставляем реальные `UserControl` по `DataTemplate`/фабрике.
- Базовые `ObservableObject` (`INotifyPropertyChanged`) + `RelayCommand` + `ObservableCollection`.

## 5. Модель данных

- **RobotDefinition**: `Id`, `Name`, `SourceKind` (`package|project|workflow|assembly`), `SourcePath`, `PackageId`, `PackageVersion`, `PackageHash`, `DefaultArguments` (`Dictionary<string,string>`), `TimeoutSeconds`, `Enabled`, `CreatedAt`.
- **Schedule**: `Id`, `RobotId`, `Name`, `Enabled`, `Trigger` (тип + параметры), `ArgumentsOverride`, `LastRunAt`, `NextRunAt`, `CreatedAt`.
- **RunRecord**: `RunId`, `RobotId`, `RobotName`, `Trigger` (`Manual|Schedule`), `ScheduleName`, `Status`, `ExitCode`, `State`, `Outputs`, `ErrorText`, `StartedAt`, `FinishedAt`, `DurationMs`, `ResultPath`, `LogPath`.
- **QueueItem**: `RunId`, `RobotId`, `EnqueuedAt`, `Priority`.

При регистрации робота из `robot.zip` читаем манифест (`RobotPackageReader.TryOpen`) и заполняем `PackageId/Version/Hash`, а список `arguments` манифеста используем как форму ввода аргументов.

## 6. Компоненты и ответственность

- `RobotRegistryService` — CRUD реестра роботов, чтение/валидация пакетов.
- `RunRepository` — журнал/очередь/расписания, атомарная запись JSON.
- `ScheduleEvaluator` — расчёт `NextRunAt` (чистая функция, полностью юнит-тестируется).
- `SchedulerService` — фоновый цикл: находит «созревшие» расписания → ставит в очередь → пересчитывает `NextRunAt`.
- `RunQueue` / `RunDispatcher` — FIFO + лимит параллельности, запуск воркеров.
- `RunnerProcessService` — сборка аргументов, запуск `RpaRunner.exe`, чтение stdout/stderr, ожидание, парсинг `result.json`, маппинг кода в статус, события для UI.
- `OrchestratorViewModel` (главная) + секционные `ViewModel` (`JournalViewModel`, `RobotsViewModel`, `QueueViewModel`, `RunningViewModel`, `SchedulerViewModel`).

## 7. Основные сценарии

1. **Запуск по требованию**: пользователь выбирает робота → жмёт «Запустить» → создаётся `RunRecord(Queued)` → `RunDispatcher` берёт из очереди → запускает `RpaRunner.exe` → обновляет статус → пишет журнал.
2. **Запуск по расписанию**: `SchedulerService` на тике находит расписание, у которого `NextRunAt <= now` → создаёт `RunRecord(Queued, Trigger=Schedule)` → дальше как в (1) → обновляет `LastRunAt/NextRunAt`.
3. **Отмена**: пользователь жмёт «Отменить» на выполняющемся прогоне → `RunnerProcessService` убивает дерево процессов → статус `Cancelled`.
4. **Перезапуск приложения**: читаем JSON; прогоны со статусом `Running` от прошлой сессии помечаем как `Failed`/`Interrupted`; очередь `Queued` возобновляем.

## 8. План UI (по вкладкам скелета)

| Вкладка | Назначение в v1 | Что делаем |
|---|---|---|
| Журнал | История запусков | Список + фильтры (статус, робот) + панель деталей (выходные аргументы, ошибка, хвост лога) |
| Задачи | Реестр роботов | Список роботов, редактор (путь к пакету, аргументы, таймаут), кнопка «Запустить сейчас» |
| Очередь задач | Ожидающие запуски | Список ожидающих, приоритет/удаление |
| В работе | Текущие прогоны | Список выполняющихся, прошедшее время, «Отменить» |
| Планировщик | Правила запуска | CRUD расписаний, привязка к роботу, «следующий запуск», вкл/выкл |
| Бизнес-процесс, Серверы | Вне v1 | Оставить `SectionPlaceholderView` |
| Справка | Документация | Статический текст (краткая справка, коды возврата) |

## 9. Детальный план по этапам и шагам (рабочая спецификация)

> **Как читать этот раздел.** Это не «концепция», а рабочая пошаговая спецификация: по каждому шагу указаны файлы, сигнатуры, структуры данных, тесты и критерий приёмки. Порядок строго последовательный: шаг считается завершённым только после зелёных тестов/сборки. Каждый шаг = отдельный коммит с сообщением вида `orchestrator: шаг 1.2 RunStatusMapper (TDD)`.

### 9.0. Рабочие соглашения (действуют на всех фазах)

1. **TDD-цикл:** сначала падающий тест в `AiRpaStudio.Tests/Orchestrator/`, затем минимальная реализация, затем рефакторинг. Без теста код не пишем.
2. **Целевые платформы:** `Rpa.Orchestrator.Core` — `net472` (старый формат `.csproj`, как `Rpa.Orchestrator.Light`); `Rpa.Orchestrator.Contracts` — `netstandard2.0` (уже есть); тесты — `net48` (SDK-style). Правило проверяет страж `TfmMatrixGuardTests`.
3. **Язык:** C# 8.0 в Core (как в `RpaRunner`/`Rpa.Orchestrator.Contracts`). В Core — только BCL, без NuGet-пакетов.
4. **Запрещённые ссылки в Core:** `PresentationCore`, `PresentationFramework`, `WindowsBase`, `System.Xaml`; запрещена ссылка на `Rpa.RobotPackaging` и MSBuild (оркестратор не собирает роботов).
5. **Время:** все временные метки моделей — `DateTimeOffset` (ISO-8601, сохраняет смещение при JSON round-trip). Локальное время — только на уровне ViewModel для отображения.
6. **Идентификаторы:** `Guid.NewGuid().ToString("N")` для всех `Id`; `RunId` дополнительно допускает читаемый префикс даты (как `RunnerOptions.ResolveRunId`).
7. **Ошибки:** публичные API ядра не бросают исключений на «ожидаемых» отказах (битый пакет, нет файла, раннер не найден) — возвращают `false` + `error`, либо событие с текстом. Исключения — только для ошибок программиста (`ArgumentNullException` и т.п.).
8. **Потокобезопасность:** очередь и диспетчер — thread-safe; сервисы UI вызывают их из фоновых задач и маршалируют результат в UI-поток через `Dispatcher`.
9. **Сторожевые тесты** (`TfmMatrixGuardTests`, `PackagePublishGuardTests`, `NuGetLegacyWfProjectReferenceTests`) обновляются **в том же коммите**, где меняется состав проектов.

### 9.1. Контракт раннера, на который опирается весь план (выжимка из кода)

#### 9.1.1. Аргументы `RpaRunner.exe` (из `RunnerOptions`)

| Флаг | Значение | Зачем оркестратору |
|---|---|---|
| `--package <path>` | путь к `robot.zip` | основной способ указать робота |
| `--package-cache <root>` | корень кэша пакетов | раскладка кэша, переиспользуется между прогонами |
| `--args <json>` | JSON-объект аргументов | передача значений по умолчанию/переопределённых |
| `--arg <Name=Value>` | один аргумент (альтернатива `--args`) | резерв; в v1 используем `--args` |
| `--run-id <id>` | идентификатор прогона | сквозная связка очереди/журнала/`result.json` |
| `--out <path>` | путь к `result.json` | чтение результата после завершения |
| `--log <path>` | путь к логу JSON-lines | «хвост» лога в деталях прогона |
| `--timeout <sec>` | предел в секундах | `RobotDefinition.TimeoutSeconds` |
| `--validate` | только проверка workflow | диагностика при регистрации (опционально) |
| `--help` / `-h` / `-?` / `/?` | справка | не используем в v1 |

Другие источники (`--project`, `--workflow`, `--assembly`, `--type`, `--bin`) в v1 **не используются** (закрытое решение №1: только `robot.zip`), но контракт зафиксирован на будущее.

#### 9.1.2. Коды возврата (`RunnerExitCode`) и маппинг

| Код | Имя enum | Строковый `Status` | Наш `RunStatus` |
|---|---|---|---|
| 0 | `Success` | `success` | `Succeeded` |
| 1 | `Faulted` | `failed` | `Failed` |
| 2 | `BadArguments` | `bad-arguments` | `BadArguments` |
| 3 | `Cancelled` | `cancelled` | `Cancelled` |
| 4 | `TimedOut` | `timeout` | `TimedOut` |
| 5 | `LoadFailed` | `load-failed` | `LoadFailed` |
| 6 | `RobotNotFound` | `not-built` | `NotBuilt` |

Плюс два «наших» статуса, которых нет в коде возврата: `Queued` и `Running` (жизненный цикл очереди) и `Interrupted` (восстановление после перезапуска: в прошлой сессии остался `Running`, а процесса уже нет).

#### 9.1.3. Схема `result.json` (из `RunnerOutcome.ToJson()`)

```json
{
  "runId": "run-guid",
  "status": "success",
  "exitCode": 0,
  "state": "Completed",
  "timedOut": false,
  "startedAt": "2026-01-01T10:00:00.0000000+03:00",
  "finishedAt": "2026-01-01T10:00:02.0000000+03:00",
  "durationMs": 2000,
  "source": "package",
  "project": "",
  "assembly": "",
  "workflow": "",
  "type": "Net472Robot.Main",
  "bin": "",
  "package": "C:\\...\\robot.zip",
  "packageId": "Net472Robot",
  "packageVersion": "1.0.0",
  "packageHash": "sha256...",
  "outputs": { "Result": "MAX" },
  "error": ""
}
```

#### 9.1.4. Манифест пакета (`RobotPackageManifest`)

Поля, которые читает оркестратор: `formatVersion`, `id`, `name`, `version`, `targetFramework`, `entryType`, `entryAssembly`, `entryWorkflow`, `createdAt`, `arguments[]` (`name`, `type`, `direction`, `defaultValue`, `required`), `dependencies[]`, `files[]` (`path`, `size`, `sha256`), `contentHash`, `warnings[]`.

Регистрация робота из пакета = `RobotPackageReader.TryOpen(path, out RobotPackage package, out string error)` → заполняем `PackageId=package.Id`, `PackageVersion=package.Version`, `PackageHash=package.PackageSha256`, список `arguments` манифеста кладём в метаданные для формы ввода.

### 9.2. Сводная таблица этапов

| Этап | Содержание | Ключевой артефакт | Оценка |
|---|---|---|---|
| Фаза 0 | Каркас `Rpa.Orchestrator.Core` + подключение к решению/тестам | собираемый Core без WPF | 0.5–1 д |
| Фаза 1 | Модели, маппинг статусов, `ScheduleEvaluator`, JSON-хранилище | чистая логика на юнит-тестах | 2–3 д |
| Фаза 2 | Команда раннера, `RunnerProcessService`, очередь, отмена | живой прогон эталона из кода | 2–3 д |
| Фаза 3 | `SchedulerService`, пропущенные запуски, восстановление | автозапуск по расписанию | 1–2 д |
| Фаза 4 | MVVM-UI, замена заглушек, настройки | рабочее окно оркестратора | 2–3 д |
| Фаза 5 | Сквозной тест, ошибки, диагностика, финальная приёмка | готовый v1 | 1–2 д |

---

### 9.3. Фаза 0 — Подготовка

**Цель:** собрать каркас `Rpa.Orchestrator.Core` без WPF-зависимостей, подключить к решению и тестам, получить зелёный smoke.

#### Шаг 0.1. Зафиксировать архитектурные решения
- Перенести выборы из «§12 Открытые решения» в «§4 Архитектурные решения» как окончательные:
  1. Источник робота — **только `robot.zip`**.
  2. Хранение — **JSON-файлы** в `%LOCALAPPDATA%\RPA\Orchestrator\`.
  3. Планировщик — **встроенный** (таймер + `ScheduleEvaluator`).
  4. Проект — **отдельный `Rpa.Orchestrator.Core`**.
  5. Отмена — **жёсткое завершение процесса** (мягкая отмена — бэклог).
- **Приёмка:** в §12 не осталось «открытых» пунктов; §4 не содержит «рекомендуется/альтернатива» в части выбранного пути.

#### Шаг 0.2. Создать проект `Rpa.Orchestrator.Core`
- Файл: `Rpa.Orchestrator.Core/Rpa.Orchestrator.Core.csproj` (старый формат, по образцу `Rpa.Orchestrator.Light.csproj`).
- Обязательные свойства:
  ```xml
  <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>
  <OutputType>Library</OutputType>
  <RootNamespace>Rpa.Orchestrator.Core</RootNamespace>
  <AssemblyName>Rpa.Orchestrator.Core</AssemblyName>
  <LangVersion>8.0</LangVersion>
  <AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>
  ```
- Ссылки: только `System`, `System.Core`, `System.Runtime.Serialization`, `System.Web.Extensions` (для `JavaScriptSerializer`). **Без** WPF.
- **Приёмка:** `msbuild Rpa.Orchestrator.Core\Rpa.Orchestrator.Core.csproj /p:Configuration=Release` = 0 ошибок.

#### Шаг 0.3. Подключить проект в `AiRpa.sln`
- Добавить проект в решение (Visual Studio → Add → Existing Project, либо правка `.sln` + `ProjectConfigurationPlatforms` для Debug/Release AnyCPU).
- **Приёмка:** `MSBuild AiRpa.sln /p:Configuration=Release` видит и собирает `Rpa.Orchestrator.Core`; в решении нет дублей GUID.

#### Шаг 0.4. Настроить ссылки
- В `Rpa.Orchestrator.Core.csproj` добавить:
  ```xml
  <ProjectReference Include="..\Rpa.Orchestrator.Contracts\Rpa.Orchestrator.Contracts.csproj" />
  <ProjectReference Include="..\Rpa.Workflow.Runtime\Rpa.Workflow.Runtime.csproj" />
  ```
- В `Rpa.Orchestrator.Light.csproj` добавить `ProjectReference` на `Rpa.Orchestrator.Core`.
- В `AiRpaStudio.Tests.csproj` добавить `ProjectReference` на `Rpa.Orchestrator.Core`.
- **Приёмка:** Core компилируется; `Rpa.Orchestrator.Light` и тесты видят namespace `Rpa.Orchestrator.Core`.

#### Шаг 0.5. Создать структуру каталогов Core
- Каталоги и namespace:
  - `Models/` → `Rpa.Orchestrator.Core.Models`
  - `Services/` → `Rpa.Orchestrator.Core.Services`
  - `Storage/` → `Rpa.Orchestrator.Core.Storage`
  - `Scheduling/` → `Rpa.Orchestrator.Core.Scheduling`
  - `Runner/` → `Rpa.Orchestrator.Core.Runner`
- **Приёмка:** в решении видны 5 пустых папок; соглашение о namespace зафиксировано в этом документе.

#### Шаг 0.6. Подготовить тестовый namespace
- Файл: `AiRpaStudio.Tests/Orchestrator/OrchestratorSmokeTests.cs`.
- Тест `CoreProject_ReferencesExpectedContracts`:
  - assert: `typeof(RunnerExitCode).Assembly` доступен из теста;
  - assert: `typeof(RobotPackageReader)` доступен;
  - assert: тип из `Rpa.Orchestrator.Core` (заглушка `OrchestratorMarker`) доступен после добавления (маркер временный, удаляем в шаге 1.1).
- **Приёмка:** `vstest.console.exe ...AiRpaStudio.Tests.dll --filter OrchestratorSmokeTests` зелёный.

#### Шаг 0.7. Обновить стражи
- Проверить `TfmMatrixGuardTests`: `Rpa.Orchestrator.Core` должен резолвиться как `net472` (совместимый TFM) — запись в `KnownProjects` **не нужна**, но `Scan_FindsKeyProjects` при необходимости дополнить именем проекта.
- Проверить `PackagePublishGuardTests` и `NuGetLegacyWfProjectReferenceTests`: оркестратор не должен ссылаться на `Rpa.RobotPackaging`/MSBuild.
- **Приёмка:** все сторожевые тесты зелёные; `Rpa.Orchestrator.Core` отсутствует в списке «нарушений TFM».

#### Определение готовности Фазы 0
`MSBuild AiRpa.sln /p:Configuration=Release` = 0 ошибок; smoke-тест зелёный; Core не ссылается на WPF и `Rpa.RobotPackaging`.

---

### 9.4. Фаза 1 — Домен и хранение (TDD)

**Цель:** вся чистая логика (модели, статусы, расчёт расписаний, JSON-хранилище) покрыта юнит-тестами без UI и процессов.

#### Шаг 1.1. Модели домена
- Файлы: `Rpa.Orchestrator.Core/Models/*.cs`.
- Перечисления:
  ```csharp
  public enum RobotSourceKind { Package, Project, Workflow, Assembly }
  public enum RunTrigger { Manual, Schedule }
  public enum RunStatus { Queued, Running, Succeeded, Failed, Cancelled, TimedOut, LoadFailed, NotBuilt, BadArguments, Interrupted }
  ```
- Классы (временные метки — `DateTimeOffset`):
  ```csharp
  public sealed class RobotDefinition {
      public string Id { get; set; }
      public string Name { get; set; }
      public RobotSourceKind SourceKind { get; set; }
      public string SourcePath { get; set; }          // путь к robot.zip
      public string PackageId { get; set; }
      public string PackageVersion { get; set; }
      public string PackageHash { get; set; }         // sha256 файла пакета
      public Dictionary<string,string> DefaultArguments { get; set; }
      public int TimeoutSeconds { get; set; }         // default 300
      public bool Enabled { get; set; }               // default true
      public DateTimeOffset CreatedAt { get; set; }
  }
  public sealed class Schedule {
      public string Id { get; set; }
      public string RobotId { get; set; }
      public string Name { get; set; }
      public bool Enabled { get; set; }
      public ScheduleTrigger Trigger { get; set; }
      public Dictionary<string,string> ArgumentsOverride { get; set; }
      public DateTimeOffset? LastRunAt { get; set; }
      public DateTimeOffset? NextRunAt { get; set; }
      public DateTimeOffset CreatedAt { get; set; }
  }
  public sealed class RunRecord {
      public string RunId { get; set; }
      public string RobotId { get; set; }
      public string RobotName { get; set; }
      public RunTrigger Trigger { get; set; }
      public string ScheduleName { get; set; }
      public RunStatus Status { get; set; }
      public int? ExitCode { get; set; }
      public string State { get; set; }
      public Dictionary<string,string> Outputs { get; set; }
      public string ErrorText { get; set; }
      public DateTimeOffset? StartedAt { get; set; }
      public DateTimeOffset? FinishedAt { get; set; }
      public long DurationMs { get; set; }
      public string ResultPath { get; set; }
      public string LogPath { get; set; }
  }
  public sealed class QueueItem {
      public string RunId { get; set; }
      public string RobotId { get; set; }
      public DateTimeOffset EnqueuedAt { get; set; }
      public int Priority { get; set; }               // default 0
  }
  ```
- **Тесты:** `Orchestrator/ModelsTests.cs` — конструкторы инициализируют коллекции непустыми (`DefaultArguments`, `Outputs`), значения по умолчанию (`TimeoutSeconds=300`, `Enabled=true`, `Priority=0`).
- **Приёмка:** модели компилируются, тесты конструкторов зелёные.

#### Шаг 1.2. `RunStatusMapper` (TDD)
- Файл: `Rpa.Orchestrator.Core/Services/RunStatusMapper.cs`.
- Сигнатура:
  ```csharp
  public static class RunStatusMapper
  {
      public static RunStatus FromExitCode(RunnerExitCode code);
      public static RunnerExitCode? ToExitCode(RunStatus status); // null для Queued/Running/Interrupted
  }
  ```
- Таблица (см. §9.1.2): `Success→Succeeded`, `Faulted→Failed`, `BadArguments→BadArguments`, `Cancelled→Cancelled`, `TimedOut→TimedOut`, `LoadFailed→LoadFailed`, `RobotNotFound→NotBuilt`.
- **Тест:** `Orchestrator/RunStatusMapperTests.cs` — 7 прямых маппингов + обратный (`Succeeded→Success` и т.д.) + `Queued/Running/Interrupted→null`.
- **Приёмка:** все 7 кодов покрыты явными assert'ами.

#### Шаг 1.3. `ScheduleEvaluator` (TDD)
- Файлы: `Rpa.Orchestrator.Core/Scheduling/ScheduleTrigger.cs`, `ScheduleEvaluator.cs`.
- Модель триггера:
  ```csharp
  public enum ScheduleTriggerKind { Interval, Daily, Weekly, Cron }
  public sealed class ScheduleTrigger {
      public ScheduleTriggerKind Kind { get; set; }
      public int IntervalMinutes { get; set; }       // Interval
      public int Hour { get; set; }                  // Daily/Weekly (0..23)
      public int Minute { get; set; }                // Daily/Weekly (0..59)
      public DayOfWeek[] DaysOfWeek { get; set; }    // Weekly
      public string Cron { get; set; }               // Cron, 5 полей
  }
  ```
- Сигнатура:
  ```csharp
  public static class ScheduleEvaluator
  {
      public static DateTimeOffset? GetNextRunAt(ScheduleTrigger trigger, DateTimeOffset fromUtc);
      public static bool TryValidate(ScheduleTrigger trigger, out string error);
  }
  ```
- Правила:
  - `Interval`: `fromUtc + IntervalMinutes` (минуты > 0, иначе `TryValidate=false`).
  - `Daily`: сегодня в `HH:mm` UTC; если время уже прошло — завтра.
  - `Weekly`: ближайший из `DaysOfWeek` вперёд от `fromUtc` с временем `HH:mm`; пустой `DaysOfWeek` — ошибка.
  - `Cron`: 5 полей (минуты, часы, день месяца, месяц, день недели), минимальный набор (`*`, числа, списки `,`, диапазоны `-`, шаг `/`); невалидный cron → `TryValidate=false`, `GetNextRunAt=null`.
- **Тест:** `Orchestrator/ScheduleEvaluatorTests.cs`:
  - `Interval_ReturnsFromPlusNMinutes`
  - `Daily_BeforeTime_ReturnsTodayAtTime`
  - `Daily_AfterTime_ReturnsTomorrowAtTime`
  - `Weekly_ReturnsNearestConfiguredDay`
  - `Cron_EveryHour_ReturnsNextHour`
  - `Cron_Invalid_ReturnsNullAndError`
  - границы: `23:59→следующий день`, `конец месяца`, `високосный год`.
- **Приёмка:** все типы повторов + границы зелёные; валидация не бросает исключений.

#### Шаг 1.4. `RunRepository` / `JsonAppDataStore` (TDD)
- Файлы: `Rpa.Orchestrator.Core/Storage/IAppDataStore.cs`, `JsonAppDataStore.cs`.
- Сигнатуры:
  ```csharp
  public interface IAppDataStore {
      string BaseDirectory { get; }
      T Load<T>(string fileName) where T : new();
      void Save<T>(string fileName, T value);
  }
  public sealed class JsonAppDataStore : IAppDataStore {
      public JsonAppDataStore(string baseDirectory);
  }
  ```
- Сериализация: `JavaScriptSerializer` (`System.Web.Extensions`) для простых DTO; временные метки — `DateTimeOffset` (сериализуются в ISO-8601). Резерв — `DataContractJsonSerializer` (если потребуется порядок/атрибуты).
- Правила:
  - `Load<T>` отсутствующего файла → `new T()` (не исключение);
  - `Save<T>` пишет в `*.tmp` в том же каталоге, затем `File.Replace(tmp, final, backup:null)`;
  - перед `File.Replace` гарантированно создаёт каталог (`Directory.CreateDirectory`).
- **Тест:** `Orchestrator/RunRepositoryTests.cs`:
  - `RoundTrip_RestoresAllFields` (все 4 модели);
  - `Load_MissingFile_ReturnsNewInstance`;
  - `Save_WritesAtomically_NoPartialFileOnFailure` (подсовываем невалидный путь/файл-каталог);
  - `SaveTwice_DoesNotDuplicate` (для списка: перезапись, а не конкатенация).
- **Приёмка:** round-trip без потерь, отсутствующий файл не валит, атомарность проверена.

#### Шаг 1.5. Хранилища приложения
- Файлы: `Rpa.Orchestrator.Core/Storage/RobotStore.cs`, `ScheduleStore.cs`, `RunStore.cs`, `QueueStore.cs`, `SettingsStore.cs`.
- Единый корень: `%LOCALAPPDATA%\RPA\Orchestrator\`.
- Схемы файлов:
  - `robots.json` → `{ "robots": [ ...RobotDefinition ] }`
  - `schedules.json` → `{ "schedules": [ ...Schedule ] }`
  - `runs.json` → `{ "runs": [ ...RunRecord ] }` (append-журнал)
  - `queue.json` → `{ "queue": [ ...QueueItem ] }`
  - `settings.json` → `{ "runnerPath": "...", "maxParallelRuns": 1, "packageCacheRoot": "...", "defaultTimeoutSeconds": 300 }`
- **Приёмка:** 5 обёрток компилируются; каждая использует `IAppDataStore` (подмена в тестах на временный каталог).

#### Шаг 1.6. Регистрация робота из пакета
- Файл: `Rpa.Orchestrator.Core/Services/RobotRegistryService.cs`.
- Сигнатуры:
  ```csharp
  public sealed class RobotRegistryService {
      public RobotRegistryService(IAppDataStore store);
      public IReadOnlyList<RobotDefinition> GetAll();
      public bool RegisterFromPackage(string pathToZip, out RobotDefinition robot, out string error);
      public bool Update(RobotDefinition robot, out string error);
      public bool Remove(string id, out string error);
  }
  ```
- `RegisterFromPackage`: `RobotPackageReader.TryOpen` → заполнить `PackageId/Version/Hash`, `SourceKind=Package`, `SourcePath=полный путь`, `DefaultArguments` из `manifest.Arguments` (только `Direction == "In"`), `TimeoutSeconds` из settings; сохранить в `robots.json`.
- **Тест:** `Orchestrator/RobotRegistryServiceTests.cs`:
  - `RegisterFromPackage_ValidZip_FillsManifestFields` (фикстура пакета, собранная в тесте/взятная из `Fixtures`);
  - `RegisterFromPackage_BadZip_ReturnsErrorWithoutThrow`;
  - `Remove_MissingId_ReturnsError`.
- **Приёмка:** валидный пакет → корректная модель; битый zip → понятная ошибка.

#### Определение готовности Фазы 1
Все тесты `Orchestrator/*` зелёные; модели round-trip без потерь; `ScheduleEvaluator` покрыт всеми типами; регистрация из пакета работает на фикстуре.

---

### 9.5. Фаза 2 — Запуск робота (TDD)

**Цель:** запуск `RpaRunner.exe` как дочернего процесса, чтение `result.json`, FIFO-очередь, лимит параллельности, отмена.

#### Шаг 2.1. `RunnerCommandBuilder` + `Quote()` (TDD)
- Файл: `Rpa.Orchestrator.Core/Runner/RunnerCommandBuilder.cs`.
- Сигнатуры:
  ```csharp
  public sealed class RunnerCommand {
      public string ExecutablePath { get; set; }
      public IReadOnlyList<string> Arguments { get; }   // сырые значения, без кавычек
      public string BuildArgumentsLine();               // Join(" ") + Quote
      public ProcessStartInfo ToStartInfo();            // UseShellExecute=false, CreateNoWindow=true, UTF-8
  }
  public static class RunnerCommandBuilder {
      public static RunnerCommand Build(RobotDefinition robot, RunRecord run, string argsJson, string runDirectory);
      public static string Quote(string argument);
  }
  ```
- Формируемая строка (порядок фиксирован):
  ```
  --package <robot.SourcePath> --package-cache <packageCacheRoot>
  --args <json> --run-id <run.RunId>
  --out <runDirectory>\<runId>.result.json --log <runDirectory>\<runId>.run.jsonl
  --timeout <robot.TimeoutSeconds>
  ```
- `Quote` повторяет логику `RpaRunnerProcessTests.BuildArguments/Quote` (кавычки вокруг значения с пробелом/табом/кавычкой; внутренняя `"` → `\"`).
- **Тест:** `Orchestrator/RunnerCommandTests.cs`:
  - `Quote_NoSpecialChars_ReturnsAsIs`
  - `Quote_WithSpace_WrapsInQuotes`
  - `Quote_WithEmbeddedQuote_Escapes`
  - `Quote_WithAmpersandPipe_DoesNotBreak`
  - `Quote_NonAscii_KeepsUtf8`
  - `Build_ProducesExpectedArgumentOrder`
  - `Build_UsesGivenRunIdAndTimeout`
- **Приёмка:** кавычки и порядок аргументов проверены; команда готова к запуску.

#### Шаг 2.2. `RunnerResultReader` (TDD)
- Файл: `Rpa.Orchestrator.Core/Runner/RunnerResultReader.cs`.
- Сигнатура:
  ```csharp
  public static class RunnerResultReader {
      public static bool TryRead(string resultPath, out RunnerOutcome outcome, out string error);
  }
  ```
- Реализация: `JavaScriptSerializer.DeserializeObject` → вручную собрать `RunnerOutcome` (или использовать `DataContractJsonSerializer`), либо читать через `Rpa.Workflow.Runtime` (если в рантайме есть готовый reader — переиспользовать).
- **Тест:** `Orchestrator/RunnerResultTests.cs` (фикстуры `Fixtures/result_*.json`):
  - `Read_Success_FillsOutputs`
  - `Read_Failed_FillsErrorText`
  - `Read_MissingFile_ReturnsFalse`
  - `Read_PartialJson_ReturnsFalseWithoutThrow`
- **Приёмка:** парсинг фикстур и негативов без исключений.

#### Шаг 2.3. `RunnerProcessService` (TDD)
- Файл: `Rpa.Orchestrator.Core/Runner/RunnerProcessService.cs`.
- Сигнатура:
  ```csharp
  public interface IRunnerProcessService {
      event Action<RunRecord> RunStarted;
      event Action<RunRecord, RunnerOutcome> RunCompleted;
      Task<RunnerOutcome> RunAsync(RunRecord run, RobotDefinition robot, CancellationToken cancellationToken);
      void Cancel(string runId);
  }
  public sealed class RunnerProcessService : IRunnerProcessService, IDisposable {
      public RunnerProcessService(string runnerPath, string packageCacheRoot, string runRootDirectory);
  }
  ```
- Логика `RunAsync`:
  1. Создать каталог `runRootDirectory\<RunId>\`.
  2. `RunnerCommandBuilder.Build(...)` + `ToStartInfo()`.
  3. Асинхронно читать stdout/stderr в UTF-8 (не блокируя UI; использовать `Task.Run` + `WaitForExit` с `CancellationToken`).
  4. По завершении: `exitCode = process.ExitCode`; `RunStatusMapper.FromExitCode`; `RunnerResultReader.TryRead` для `Outputs/State/DurationMs`.
  5. Если `cancellationToken` сработал или таймаут процесса (`robot.TimeoutSeconds + grace 30s`) — убить дерево и выставить `TimedOut`/`Cancelled`.
  6. Записать в `RunRecord`: `StartedAt/FinishedAt/DurationMs/ResultPath/LogPath/ErrorText` (stderr при падении раннера без `result.json`).
  7. Поднять `RunStarted`/`RunCompleted`.
- **Тест:** `Orchestrator/RunnerProcessServiceTests.cs` (фейковый exe-фикстура, не реальный робот):
  - `RunAsync_FakeExe_Success_FillsRecord`
  - `RunAsync_FakeExe_Failure_MapsStatus`
  - `RunAsync_Timeout_KillsProcess`
  - `Cancel_KillsProcessTree`
- **Приёмка:** процесс запускается/завершается/отменяется; события поднимаются; UI-независимость обеспечена (без `WaitForExit` в UI-потоке).

#### Шаг 2.4. `RunQueue` / `RunDispatcher` (TDD)
- Файлы: `Rpa.Orchestrator.Core/Services/IRunQueue.cs`, `RunQueue.cs`, `RunDispatcher.cs`.
- Сигнатуры:
  ```csharp
  public interface IRunQueue {
      void Enqueue(QueueItem item);
      bool TryDequeue(out QueueItem item);
      int Count { get; }
      event Action<QueueItem> ItemEnqueued;
  }
  public sealed class RunDispatcher : IDisposable {
      public RunDispatcher(IRunQueue queue, IRunnerProcessService runner, int maxParallelRuns);
      public event Action<RunRecord> RunStateChanged;
      public void Start();
      public Task StopAsync();
  }
  ```
- Реализация: `ConcurrentQueue<QueueItem>` + воркеры с `SemaphoreSlim(maxParallelRuns)`; `maxParallelRuns` по умолчанию 1 (из `settings.json`).
- Жизненный цикл прогона: `Queued → Running → Succeeded|Failed|Cancelled|TimedOut|LoadFailed|NotBuilt|BadArguments`.
- **Тест:** `Orchestrator/RunQueueTests.cs`:
  - `Enqueue_Dequeue_FifoOrder`
  - `TwoItems_LimitOne_RunSequentially`
  - `Cancel_QueuedItem_RemovesWithoutRun`
  - `RunStateChanged_FiresOnRunningAndCompleted`
- **Приёмка:** FIFO и лимит параллельности проверены; события корректны.

#### Шаг 2.5. Отмена прогона (v1 — жёсткая)
- `RunnerProcessService.Cancel(runId)`: `Process.Kill(entireProcessTree: true)`; статус → `Cancelled`; ожидающий в очереди прогон → `Cancelled` без запуска.
- **Тест:** в `RunnerProcessServiceTests` — `Cancel_KillsProcessTree` (фикстура, порождающая дочерний процесс).
- **Приёмка:** отмена завершает дерево процессов; статус корректный.

#### Шаг 2.6. Интеграционный тест на эталонном роботе
- Файл: `Orchestrator/RunnerProcessIntegrationTests.cs` (по образцу `RpaRunnerProcessTests`).
- Тесты:
  - `Runner_RunsReferencePackage_ReturnsSucceededAndOutputs` — реальный `RpaRunner.exe` на эталоне `Net472Robot` (пакет из `Fixtures`, либо собранный `RpaPack`).
  - `Runner_ReferenceRobot_Faulted_MapsToFailed`.
  - `Runner_Cancel_DuringRun_ReturnsCancelled`.
- **Приёмка:** живой прогон эталона через Core возвращает `Succeeded` + `Result=MAX`; отмена возвращает `Cancelled`.

#### Определение готовности Фазы 2
Юнит-тесты команды/результата/очереди зелёные; интеграционный тест запускает эталон и возвращает корректный статус; отмена завершает дерево процессов.

---

### 9.6. Фаза 3 — Планировщик (TDD)

**Цель:** автоматический запуск по расписанию, расчёт `NextRunAt`, политика пропущенных, восстановление после перезапуска.

#### Шаг 3.1. `SchedulerService` — фоновый цикл (TDD)
- Файл: `Rpa.Orchestrator.Core/Scheduling/SchedulerService.cs`.
- Сигнатура:
  ```csharp
  public sealed class SchedulerService : IDisposable {
      public SchedulerService(
          Func<IReadOnlyList<Schedule>> scheduleProvider,
          IRunQueue queue,
          TimeSpan tickInterval,
          Func<DateTimeOffset> utcNow);
      public event Action<Schedule, RunRecord> ScheduleTriggered;
      public void Start();
      public void Stop();
  }
  ```
- Тик (15–30 с, тестируем с `tickInterval=50ms`): для каждого `Enabled` расписания с `NextRunAt <= now`:
  1. создать `RunRecord { RunId, RobotId, RobotName, Trigger=Schedule, ScheduleName, Status=Queued }`;
  2. `queue.Enqueue(...)`;
  3. `NextRunAt = ScheduleEvaluator.GetNextRunAt(trigger, now)`;
  4. `LastRunAt = now`;
  5. `ScheduleTriggered(...)` + сохранить `schedules.json`.
- **Приёмка:** due-расписание попадает в очередь, `NextRunAt` пересчитан.

#### Шаг 3.2. Политика пропущенных запусков
- Если `NextRunAt` в прошлом и приложение было закрыто (определяем по разнице `now - NextRunAt > tickInterval`): **не** ставить в очередь, записать событие «missed» и пересчитать `NextRunAt` вперёд.
- **Приёмка:** пропущенный запуск не порождает очередь задним числом.

#### Шаг 3.3. Персистентность `LastRunAt/NextRunAt` и восстановление
- После каждого пересчёта — `ScheduleStore.Save`.
- При старте: читать `schedules.json`, `queue.json`, `runs.json`.
  - `RunRecord.Status == Running` от прошлой сессии → `Interrupted`.
  - `QueueItem` со статусом `Queued` → возобновить.
  - `Schedule.NextRunAt == null` → пересчитать от `now`.
- **Приёмка:** состояние консистентно после перезапуска.

#### Шаг 3.4. Тесты планировщика
- Файл: `Orchestrator/SchedulerServiceTests.cs` (in-memory очередь, фейковый `utcNow`, короткий тик):
  - `DueSchedule_EnqueuesAndRecalculatesNextRunAt`
  - `DisabledSchedule_DoesNotFire`
  - `MissedSchedule_IsSkippedAndRecalculated`
  - `NextRunAt_IsPersistedAfterFire`
- **Приёмка:** сценарий «расписание → очередь → пересчёт» воспроизводится детерминированно.

#### Определение готовности Фазы 3
Тесты планировщика зелёные; пропущенные запуски не создают очередь задним числом; `NextRunAt` пересчитывается и сохраняется.

---

### 9.7. Фаза 4 — UI (MVVM)

**Цель:** заменить заглушки `SectionPlaceholderView` реальными `UserControl`, связать с Core через ViewModel.

#### Шаг 4.1. База MVVM
- Файлы: `Rpa.Orchestrator.Light/ViewModels/ObservableObject.cs`, `RelayCommand.cs`, `AsyncRelayCommand.cs`.
- `ObservableObject` — `INotifyPropertyChanged` с `Set<T>(ref field, value, [CallerMemberName])`.
- `RelayCommand` — `ICommand` + `CanExecute`; `AsyncRelayCommand` — async-обёртка с блокировкой повторного вызова (`IsRunning`).
- **Приёмка:** команды работают, CanExecute обновляется через `CommandManager`/ручной `RaiseCanExecuteChanged`.

#### Шаг 4.2. Каркас секций
- `MainWindow.xaml.cs` заменить `NavItem` на фабрику секций; `SectionContent.Content` = созданный `UserControl`.
- Секции: реальные — «Журнал», «Задачи», «Очередь задач», «В работе», «Планировщик», «Справка»; заглушки — «Бизнес-процесс», «Серверы».
- **Приёмка:** 8 вкладок открываются; 5 целевых рендерят реальные View.

#### Шаг 4.3. Вкладка «Задачи» (реестр роботов)
- `ViewModels/RobotsViewModel.cs` + `Views/RobotsView.xaml`.
- Команды: `AddRobotCommand`, `EditRobotCommand`, `DeleteRobotCommand`, `RunNowCommand`, `RefreshCommand`.
- Форма: путь к `robot.zip` (диалог выбора файла), аргументы по умолчанию (DataGrid `Key/Value`), таймаут.
- **Приёмка:** добавить/изменить/удалить робота; «Запустить сейчас» создаёт `RunRecord(Queued)`.

#### Шаг 4.4. Вкладка «Журнал»
- `ViewModels/JournalViewModel.cs` + `Views/JournalView.xaml`.
- Список + фильтр по статусу/роботу + поиск; детали: выходные аргументы, `ErrorText`, «хвост» лога (последние N строк `run.jsonl`).
- Подписка на `RunCompleted` для живого обновления.
- **Приёмка:** фильтры/поиск работают; детали показывают outputs и ошибку.

#### Шаг 4.5. Вкладка «Очередь задач»
- `ViewModels/QueueViewModel.cs` + `Views/QueueView.xaml`.
- Команды: `RemoveCommand`, `CancelCommand` (для ожидающих).
- **Приёмка:** ожидающие отображаются, удаление/отмена работают.

#### Шаг 4.6. Вкладка «В работе»
- `ViewModels/RunningViewModel.cs` + `Views/RunningView.xaml`.
- Список выполняющихся + прошедшее время (DispatcherTimer, 1 с) + «Отменить».
- **Приёмка:** прошедшее время обновляется; отмена работает.

#### Шаг 4.7. Вкладка «Планировщик»
- `ViewModels/SchedulerViewModel.cs` + `Views/SchedulerView.xaml`.
- CRUD расписаний, привязка к роботу, тип повтора, «следующий запуск», вкл/выкл.
- **Приёмка:** создать/изменить/удалить расписание; `NextRunAt` отображается.

#### Шаг 4.8. Вкладка «Справка»
- `Views/HelpView.xaml` — статический текст + таблица кодов `RunnerExitCode` (из `RunnerExitCodes.Table()`).
- **Приёмка:** справка показывает 7 кодов с описаниями.

#### Шаг 4.9. Настройки
- `ViewModels/SettingsViewModel.cs` + `Views/SettingsView.xaml` (или панель).
- Поля: `runnerPath`, `maxParallelRuns`, `packageCacheRoot`, `defaultTimeoutSeconds`.
- Сохранение в `settings.json` через `SettingsStore`.
- **Приёмка:** настройки сохраняются и применяются при следующем запуске.

#### Шаг 4.10. Ручной smoke
- Сценарий: добавить эталонный `robot.zip` → запустить → статус и результат в журнале → создать расписание → дождаться автозапуска → отменить выполняющийся прогон.
- **Приёмка:** сценарий проходит без «замерзания» UI.

#### Определение готовности Фазы 4
Все 8 вкладок открываются; 5 целевых функциональны; UI не блокируется при прогоне; smoke пройден вручную.

---

### 9.8. Фаза 5 — Интеграция и hardening

**Цель:** сквозная проверка, устойчивость к ошибкам, диагностика, финальная приёмка.

#### Шаг 5.1. Сквозной тест
- Файл: `Orchestrator/EndToEndTests.cs`.
- Сценарий: `ScheduleEvaluator` → `SchedulerService` → `RunQueue` → `RunnerProcessService` (фейковый exe) → `RunStore`.
- **Приёмка:** статусы и `NextRunAt` корректны по всей цепочке.

#### Шаг 5.2. Обнаружение `RpaRunner.exe`
- Файл: `Rpa.Orchestrator.Core/Runner/RunnerLocator.cs`.
- Порядок поиска:
  1. `settings.json → runnerPath`;
  2. рядом с `Rpa.Orchestrator.Light.exe`;
  3. `RpaRunner\bin\<Config>\net472\RpaRunner.exe` (Debug → Release).
- **Приёмка:** путь резолвится; при отсутствии — понятная ошибка «раннер не найден, соберите решение».

#### Шаг 5.3. Обработка ошибок
- Сценарии: раннер не найден; битый `robot.zip`; нет прав на каталог; `result.json` отсутствует; процесс упал без кода.
- Каждый случай → сообщение в UI + корректный статус в журнале, без краха приложения.
- **Приёмка:** ни один сценарий не валит приложение.

#### Шаг 5.4. Восстановление после перезапуска
- Старт: загрузить JSON; `Running→Interrupted`; `Queued→возобновить`; `NextRunAt==null→пересчитать`.
- **Приёмка:** закрыть во время прогона → открыть → состояние консистентно.

#### Шаг 5.5. Справка и диагностика
- Дополнить «Справку» описанием каталога `%LOCALAPPDATA%\RPA\Orchestrator\` и кодами возврата.
- Добавить простой лог приложения (JSON-lines/текст) в тот же каталог.
- **Приёмка:** диагностика доступна без отладчика.

#### Шаг 5.6. Финальная сборка и тесты
- `MSBuild AiRpa.sln /p:Configuration=Release` = 0 ошибок.
- `vstest.console.exe AiRpaStudio.Tests\bin\Debug\net48\AiRpaStudio.Tests.dll` — все зелёные.
- Стражи: TFM, отсутствие WPF-зависимостей, отсутствие ссылки на `Rpa.RobotPackaging`.
- **Приёмка (= DoD проекта):** собрано без ошибок, все тесты зелёные, сквозной сценарий воспроизводится, вручную проверены запуск по требованию/расписанию, отмена, журнал, восстановление очереди.

---

### 9.9. Раскладка файлов Core и Light (целевая структура)

```
Rpa.Orchestrator.Core/
  Rpa.Orchestrator.Core.csproj            # net472, без WPF
  Models/
    RobotDefinition.cs
    Schedule.cs
    ScheduleTrigger.cs
    RunRecord.cs
    QueueItem.cs
    Enums.cs                              # RobotSourceKind, RunTrigger, RunStatus
  Services/
    RunStatusMapper.cs
    RobotRegistryService.cs
    IRunQueue.cs
    RunQueue.cs
    RunDispatcher.cs
  Storage/
    IAppDataStore.cs
    JsonAppDataStore.cs
    RobotStore.cs
    ScheduleStore.cs
    RunStore.cs
    QueueStore.cs
    SettingsStore.cs
  Scheduling/
    ScheduleEvaluator.cs
    SchedulerService.cs
  Runner/
    RunnerCommandBuilder.cs
    RunnerResultReader.cs
    RunnerProcessService.cs
    RunnerLocator.cs

Rpa.Orchestrator.Light/
  ViewModels/
    ObservableObject.cs
    RelayCommand.cs
    AsyncRelayCommand.cs
    OrchestratorViewModel.cs
    RobotsViewModel.cs
    JournalViewModel.cs
    QueueViewModel.cs
    RunningViewModel.cs
    SchedulerViewModel.cs
    SettingsViewModel.cs
  Views/
    RobotsView.xaml(.cs)
    JournalView.xaml(.cs)
    QueueView.xaml(.cs)
    RunningView.xaml(.cs)
    SchedulerView.xaml(.cs)
    HelpView.xaml(.cs)
    SettingsView.xaml(.cs)

AiRpaStudio.Tests/
  Orchestrator/
    OrchestratorSmokeTests.cs
    ModelsTests.cs
    RunStatusMapperTests.cs
    ScheduleEvaluatorTests.cs
    RunRepositoryTests.cs
    RobotRegistryServiceTests.cs
    RunnerCommandTests.cs
    RunnerResultTests.cs
    RunnerProcessServiceTests.cs
    RunQueueTests.cs
    SchedulerServiceTests.cs
    RunnerProcessIntegrationTests.cs
    EndToEndTests.cs
  Fixtures/
    result_success.json
    result_failed.json
    fake_runner.exe (или скрипт-фикстура)
```

### 9.10. Матрица покрытия (тест → требование)

| Тест | Требование |
|---|---|
| `RunStatusMapperTests` | F6, контракт кодов возврата |
| `ScheduleEvaluatorTests` | F3 |
| `RunRepositoryTests` | F8 |
| `RobotRegistryServiceTests` | F1 |
| `RunnerCommandTests` / `RunnerResultTests` | F2 |
| `RunnerProcessServiceTests` / `RunQueueTests` | F4, F5, F7 |
| `SchedulerServiceTests` | F3, F8 |
| `RunnerProcessIntegrationTests` | F2 (живой раннер) |
| `EndToEndTests` | F2–F8 (сквозной) |

---

## 10. План тестирования (TDD, все тесты в `AiRpaStudio.Tests`)

- `Orchestrator\ScheduleEvaluatorTests` — next-run, границы, cron.
- `Orchestrator\RunStatusMapperTests` — все 7 кодов возврата.
- `Orchestrator\RunRepositoryTests` — round-trip, атомарность, отсутствующий файл.
- `Orchestrator\RunnerCommandTests` — сборка аргументов и кавычки.
- `Orchestrator\RunnerResultTests` — парсинг `result.json`, негативы.
- `Orchestrator\RunQueueTests` — FIFO, лимит параллельности, отмена.
- `Orchestrator\SchedulerServiceTests` — due-расписания, missed, персистентность.
- `Orchestrator\RunnerProcessIntegrationTests` — живой `RpaRunner.exe` на эталоне (по образцу `RpaRunnerProcessTests`).
- Стражи: `Rpa.Orchestrator.Core` — `net472` и **без** WPF-зависимостей; оркестратор не ссылается на `Rpa.RobotPackaging`/MSBuild (не собирает роботов).

## 11. Риски и ограничения

- **Отмена** в v1 — жёсткое завершение процесса (не «мягкая» WF-отмена).
- **Сложные cron** — в v1 ограниченный набор повторов; полный cron/Quartz — бэклог.
- **Пропущенные запуски** при закрытом приложении — v1 пропускает (с отметкой).
- **Один пользователь/одна машина** — нет авторизации и сетевых очередей.
- **`RpaRunner.exe` должен быть собран** — предусмотреть понятную диагностику «раннер не найден».

## 12. Открытые решения

Открытых решений нет — все архитектурные развилки закрыты и зафиксированы в §4:

1. Источник робота — **только `robot.zip`**.
2. Хранение — **JSON-файлы** в `%LOCALAPPDATA%\RPA\Orchestrator\`.
3. Планировщик — **встроенный** (таймер + `ScheduleEvaluator`).
4. Проект — **отдельный `Rpa.Orchestrator.Core`**.
5. Отмена — **жёсткое завершение процесса** (мягкая отмена — бэклог).

## 13. Определение готовности (DoD)

- Решение собирается без ошибок (`MSBuild AiRpa.sln /p:Configuration=Release`).
- Все тесты проходят (`vstest.console.exe AiRpaStudio.Tests\bin\Debug\net48\AiRpaStudio.Tests.dll`).
- Вручную проверено: запуск по требованию, запуск по расписанию, отмена, журнал, восстановление очереди после перезапуска.
- План задокументирован и согласован.
