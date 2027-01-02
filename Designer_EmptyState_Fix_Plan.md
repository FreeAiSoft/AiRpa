# План правки: заглушка пустого дизайнера не появляется при открытом проекте

Статус: **реализовано** (этапы 1-5 закрыты — раздел 14 «Что сделано»; причина дефекта найдена и вылечена в раунде 4 — раздел 16).
Связанный документ: `AiRpaStudio\Docs\Designer_EmptyState_Plan.md` (реализованный план самой заглушки —
клеточка + плита-подсказка). Этот файл — только план исправления дефекта.

> Файл лежит в корне репозитория по конвенции рабочих планов (`LogPanel_Theme_Fix_Plan.md`,
> `PropertyPanel_Background_Fix_Plan.md`, `Menu_Style_Unification_Plan.md`): корень стражами не
> проверяется. Если позже переносить его в `AiRpaStudio\Docs`, сначала добавить имя файла в
> `DocsLocaleGuardTests.AllowedRootDocs`, иначе `DocsDirectory_ContainsOnlyLocaleFolders` покраснеет.

---

## 0. Что наблюдалось

Проект **открыт**, в панели документов **нет ни одной вкладки** (активности в редактор не загружены),
ожидали полотно в клеточку — увидели **просто пустую тёмную область**. То есть заглушки нет вообще:
ни клеточки, ни плиты-подсказки. В сценарии «проект не загружен» (старт студии) замечание не заявлено.

Вывод: дефект **привязан к состоянию «проект открыт, вкладок нет»**, а не к самой разметке заглушки.

---

## 1. Факты по исходникам (что уже есть в коде)

| Что | Где | Следствие для дефекта |
|---|---|---|
| Заглушка объявлена **внутри `ControlTemplate` панели документов**: `ContentPanel` → `Grid` → `EmptyStateHost` + `PART_SelectedContentHost` | `AvalonDock.Themes.Metro\Theme.xaml:1018-1046` | Заглушка существует ровно столько, сколько существует **UI-элемент** `LayoutDocumentPaneControl`. Нет панели в раскладке — нет контрола — нет заглушки. |
| Видимость включает `DataTrigger` по `Model.ChildrenCount == 0` | `AvalonDock.Themes.Metro\Theme.xaml:1081-1086` | Критерий — «нет **вкладок**», а не «нет **видимых** вкладок»: любой `LayoutDocument` в панели (даже с пустым/снятым контентом) прячет заглушку. |
| `LayoutDocumentPaneControl` создаётся `DockingManager.CreateUIElementForModel` **только для `LayoutDocumentPane`, реально лежащей в модели раскладки** | `AvalonDock\DockingManager.cs:1604-1609` | Если панель потерялась при восстановлении раскладки, показать заглушку нечем. |
| Раскладка студии поднимается из `Properties.Settings.Default.ADLayout`; `docGroup` подменяется первой найденной панелью, при её отсутствии пишется только WARNING | `AiRpaStudio\Views\MainView.xaml.cs:652-757` (ветка `documentPanes.Count == 0` — `:735`) | `docGroup`, созданный в `InitializeControls` (`:141`), в этом случае **остаётся вне раскладки**. |
| `FindAllDocumentPanes` обходит **всё** дерево, включая плавающие окна | `AiRpaStudio\Views\MainView.xaml.cs:807-831` | `documentPanes[0]` может оказаться панелью **плавающего** окна: панель документов главного окна тогда отсутствует. |
| Панель гарантированно вставляется в раскладку **только** в `CreateDefaultLayout` | `AiRpaStudio\Views\MainView.xaml.cs:894-896` | Ветка «раскладка из настроек» такой гарантии не даёт. |
| `LayoutRoot.CollectGarbage()` удаляет пустые панели; щадит только **последнюю панель документов главного окна** | `AvalonDock\Layout\LayoutRoot.cs:366-402` | Панель, оказавшаяся в плавающем окне, под защиту не попадает и удаляется. |
| `LayoutSerializer` вызывает `CollectGarbage()` сразу после десериализации, когда документы уже отменены | `AvalonDock\Layout\LayoutSerializer.cs:132` + `AiRpaStudio\Views\MainView.xaml.cs:717` (`args.Cancel = true` для `LayoutDocument`) | На момент чистки панели пусты — идеальные кандидаты на удаление. |
| Подложка `DockingManager` — `AvalonDock_Backdrop` = `Dock.Backdrop` = `#141519` | `AvalonDock.Themes.Metro\Theme.xaml:1294-1296` | Это **ровно цвет полотна макета**: когда заглушки нет, область выглядит «пустой, но правильного цвета» — дефект маскируется под «сетка просто не нарисовалась». |
| `Content` хоста берётся как `DataContext` **предка `DockingManager`** | `AvalonDock.Themes.Metro\Theme.xaml:1039` | В отцепленном (floating) окне предка-менеджера нет → `Content = null` → `ContentTemplate` не применяется → та же пустота, но уже в плавающем окне. |
| Состояние «проект открыт» тянет `RestoreSessionState` (вкладки из сессии, буферы) и NuGet-вкладку из раскладки | `AiRpaStudio\Models\Main.cs:1382-1440`, `AiRpaStudio\Views\MainView.xaml.cs:703-711` | Именно в сценарии «проект открыт» в панель могут попасть вкладки с несостоявшимся контентом. |
| Стражи заглушки проверяют **только** свежий `DockingManager` с панелью по умолчанию | `AiRpaStudio.Tests\DesignerEmptyStateTests.cs` (`DocumentPane_ShowsEmptyStateHost_OnlyWithoutDocuments`) | Сценарии «раскладка из настроек», «панели нет», «вкладка есть, контента нет», «плавающее окно» тестами **не покрыты** — потому дефект и прошёл. |

---

## 2. Версии причины (в порядке вероятности)

### В1. Запущена старая сборка / старый процесс студии (проверяется за 30 секунд)
Студия могла быть запущена до сборки; закрытие окна без выхода процесса или запуск из другой папки
(`bin\Release` вместо `bin\Debug`) дают ровно «пустоту без сетки».

**Проверка:** полностью закрыть студию, сверить время изменения `AiRpaStudio\bin\<cfg>\AiRpaStudio.exe`
со временем правок, запустить заново, открыть проект, посмотреть панель документов.

### В2. В раскладке нет панели документов главного окна (наиболее вероятная причина «пустоты»)
Механизмы (все три ведут к одному результату):
1. `documentPanes.Count == 0` после десериализации `ADLayout` — `docGroup` остаётся вне раскладки
   (`MainView.xaml.cs:728-741`);
2. `docGroup = documentPanes[0]` выбрал панель **плавающего** окна (`FindAllDocumentPanes` не фильтрует);
3. панель удалена `CollectGarbage` при десериализации/закрытии вкладок.

Результат: `LayoutDocumentPaneControl` не создаётся → заглушки нет; видна подложка `#141519`, то есть
«просто пустота» **цвета полотна макета**. Дополнительный симптом (важно проверить!): в этом
состоянии **файлы некуда открывать** — вкладка не появляется визуально.

**Проверка:** открыть проект, затем открыть любой `.xaml` из панели «Проекты».
- вкладка появилась → панель в раскладке есть, причина не в В2 (идти к В3);
- вкладки не видно → В2 подтверждена.

### В3. В панели есть документы, но их содержимое пустое или скрытое
`ChildrenCount > 0` → триггер `Theme.xaml:1081-1086` прячет заглушку, а показывать нечего
(вкладка без контента, вкладка из сессии/буфера, вкладка NuGet, `IsVisible = false`).

**Проверка:** в состоянии «пусто» посмотреть `log.txt` (ошибки `CmdTryLoadFile`/восстановления вкладок),
а также проверить, видна ли полоса вкладок (`Model.ShowHeader`): если полоса есть — документы в панели
точно есть (В3).

### В4. Заглушка «уехала» в плавающее окно
Если `docGroup` — панель отцепленного окна, то хост рисуется там, а его `Content` (привязка к
`DataContext` предка-`DockingManager`, `Theme.xaml:1039`) не резолвится → `Content = null` → шаблон не
применяется → в плавающем окне тоже пусто.

**Проверка:** после открытия проекта посмотреть, нет ли отдельного окна-дока (иногда уезжает за
пределы экрана — `Alt+Tab`, «Окно → …»).

---

## 3. Этап 0. Подтвердить причину (без правок кода, ~5 минут)

Заполнить таблицу по трём состояниям на **свежей** сборке:

| № | Состояние | Ожидание | Что видно | Вывод |
|---|---|---|---|---|
| 1 | старт студии, проект не загружен | клеточка + «Проект не открыт» | | если пусто → В1/В4 или шаблон не найден |
| 2 | проект открыт, вкладок нет | клеточка + «Файл не открыт» | | если пусто, а (1) ок → В2/В3 |
| 3 | открыть любой файл в (2), затем закрыть | клеточка возвращается | | если вкладка не появилась → В2 |
| 4 | то же, но при открытой панели NuGet | заглушки нет | | контроль |

Плюс: приложить последние 50 строк `log.txt` (там уже пишутся `WARNING: No document panes found in
deserialized layout!`, ошибки восстановления сессии и ошибки открытия файлов).

**Решение о правках принимается по результату таблицы**, но этапы 2-4 (Ф1-Ф3) полезны независимо от
версии: они закрывают класс дефектов «заглушка есть только там, где есть UI-панель».

---

## 4. Этап 1. Диагностика (одна правка, чтобы причина попадала в журнал)

`AiRpaStudio\Views\MainView.xaml.cs`:
- при `LayoutChanged` (уже есть обработчик `DockManager_LayoutChanged`) писать **одну** строку в `log.txt`:
  `EmptyState: panes=<N>, paneInMainWindow=<да/нет>, children=<M>, visibleHost=<да/нет>`;
- писать её только при изменении значений (не спамить журнал на каждый чих раскладки);
- строку `WARNING: No document panes found in deserialized layout!` (`:735`) поднять до `Error`-уровня и
  дополнить числом найденных панелей и признаком «панель из плавающего окна».

Зачем: следующий такой вопрос закрывается по журналу, без гаданий.

---

## 5. Этап 2. Ф1 — панель документов главного окна обязана быть в раскладке всегда

`AiRpaStudio\Views\MainView.xaml.cs`, `PrepareLayout()` (`:652-757`) и `FindAllDocumentPanes()` (`:807-831`):

1. `FindAllDocumentPanes` — вернуть **две** выборки (или фильтровать на месте):
   панели главного окна (`FindParent<LayoutDocumentFloatingWindow>() == null`) и панели плавающих окон.
2. `docGroup` брать **только** из панелей главного окна. Если панелей главного окна нет:
   - если есть панель в плавающем окне — вернуть её в главное окно (пересобрать раскладку по
     `CreateDefaultLayout`-схеме) **или** создать новую панель и вставить в центр;
   - если панелей нет вообще — вставить `docGroup` в центральную `LayoutDocumentPaneGroup` (как в
     `CreateDefaultLayout`, `:894-896`) и записать это в журнал.
3. После десериализации — инвариант: `staging.Layout.Descendents().OfType<LayoutDocumentPane>()` в главном
   окне содержит **ровно одну** панель, и это `docGroup`.

Побочный (и главный) эффект: исправляется и функциональный дефект «файл открылся, а вкладки не видно».

---

## 6. Этап 3. Ф2 — страховка после подъёма раскладки

`AiRpaStudio\Views\MainView.xaml.cs`, `AttachPreparedLayout()` (`:780-800`):
- после `dockManager.Layout = _preparedLayoutRoot` проверить тот же инвариант;
- если панели документов в главном окне нет — добавить `docGroup` в центральную
  `LayoutDocumentPaneGroup` (или пересобрать раскладку `CreateDefaultLayout`) и записать в журнал;
- порядок важен: проверка идёт **после** подъёма, но **до** `docGroupHelper = new DocGroupHelper(...)`
  (`:1293`) и до восстановления вкладок сессии.

---

## 7. Этап 4. Ф3 — критерий «пусто» и «фантомные» вкладки

1. **Критерий показа заглушки расширить** до «в панели нет **видимых** документов»:
   - вариант А (рекомендуемый, без правок темы): студия сама не держит в панели вкладки без контента —
     в `DocGroupHelper.AddDocument` (`AiRpaStudio\Helpers\DocGroupHelper.cs:131-190`) и в путях
     восстановления сессии (`Main.cs:1382-1440`) при неудачной загрузке вкладку **не добавлять**
     (или удалять сразу после `Closed`), с записью причины в журнал;
   - вариант Б (если «фантомы» неизбежны): в теме второй триггер на `Model.SelectedContent == null`
     (у панели с документами выбранный контент всегда не пуст) — тогда условие
     «`ChildrenCount == 0` **или** `SelectedContent == null`».
2. **Плавающие окна (Ф4):** `Content` хоста (`Theme.xaml:1039`) не должен зависеть от предка
   `DockingManager`. Варианты:
   - привязка к `DataContext` окна: `{Binding DataContext, RelativeSource={RelativeSource AncestorType={x:Type Window}}}`;
   - либо запретить показ заглушки внутри плавающего окна (`Model.IsHostedInFloatingWindow == false` в
     условии) — пустое плавающее окно AvalonDock и так закрывает.
   Выбранный вариант закрепить тестом (см. этап 5, тест 5).

---

## 8. Этап 5. Тесты-стражи (TDD: сначала красные, потом зелёные)

`AiRpaStudio.Tests\DesignerEmptyStateTests.cs` — добавить (существующий
`DocumentPane_ShowsEmptyStateHost_OnlyWithoutDocuments` остаётся):

1. `EmptyState_ShownWhenLayoutRestoredWithoutDocumentPane` — десериализовать в `DockingManager`
   раскладку XML **без** `LayoutDocumentPane` (как это делает студия в `PrepareLayout`), применить
   `MetroTheme` + ресурсы студии → после Ф1 в главном окне есть панель документов, `EmptyStateHost`
   виден.
2. `PrepareLayout_KeepsDocumentPaneInMainWindow` — панель из плавающего окна не становится `docGroup`
   (или возвращается в главное окно); `docGroup.Parent` не `null`.
3. `EmptyState_ShownWhenPaneHasNoVisibleDocuments` — в панели лежит `LayoutDocument` с
   `Content = null`/невидимой вкладкой → заглушка видна (проверка варианта Б этапа 4).
4. `EmptyState_HiddenWhenNuGetDocumentOpen` — контроль: вкладка NuGet (документ с контентом) прячет
   заглушку.
5. `EmptyState_HostContentResolvesInFloatingWindow` — в отцепленном окне `EmptyStateHost.Content`
   не пуст (или хост там скрыт по `IsHostedInFloatingWindow`).
6. `DockManager_LogsEmptyStateDiagnostics` — строка диагностики этапа 1 пишется один раз на изменение
   состояния (проверка по тексту исходника, как принято в проекте).

Расширить существующие сторожа:
- `ThemeAcceptanceTests` / `ThemeXamlTests` — если в теме появится второй триггер (вариант Б этапа 4),
  он обязан ссылаться только на `AvalonDock_*`/`Studio.*` (страж
  `ThemeXaml_EveryDynamicResourceKeyIsWrittenByStudio` уже это ловит).
- `StartupPerformanceGuardTests` — правки `PrepareLayout`/`AttachPreparedLayout` не должны добавлять
  синхронной работы на старте (проверка панелей — один обход дерева, допустимо).

---

## 9. Этап 6. Приёмка (глазами + снимок)

Инструмент: `tools\designer-ui-diagnostics\Get-UiSnapshot.ps1` (снимок + гистограмма цветов).

| Сценарий | Ожидание |
|---|---|
| старт студии, проект не загружен | клеточка + «Проект не открыт», 2 кнопки |
| проект открыт, вкладок нет | клеточка + «Файл не открыт», 2 кнопки |
| проект открыт, открыть файл | заглушки нет, вкладка видна |
| закрыть последний файл | заглушка вернулась |
| открыта панель NuGet | заглушки нет |
| закрыть проект (`CmdCloseProject`) | подсказка переключилась на «Проект не открыт» |
| раскладка из настроек (`ADLayout`) без панели документов | панель документов есть, заглушка видна |
| переключение темы dark ↔ light | полотно/линии из своей палитры, текст читается |

Дополнительно: в журнале `log.txt` — одна диагностическая строка состояния заглушки на каждое
изменение, без «WARNING: No document panes found».

---

## 10. Файлы, которые будут затронуты

| Файл | Что меняется | Этап |
|---|---|---|
| `AiRpaStudio\Views\MainView.xaml.cs` | `PrepareLayout`, `FindAllDocumentPanes`, `AttachPreparedLayout`, диагностика в `DockManager_LayoutChanged` | 1, 2, 3 |
| `AiRpaStudio\Helpers\DocGroupHelper.cs`, `AiRpaStudio\Models\Main.cs` | не оставлять вкладки без контента (вариант А этапа 4) | 4 |
| `AvalonDock.Themes.Metro\Theme.xaml` | только если выбран вариант Б этапа 4 (второй триггер) и/или правка привязки `Content` для плавающих окон | 4 |
| `AiRpaStudio.Tests\DesignerEmptyStateTests.cs` | новые стражи 1-6 | 5 |
| `AiRpaStudio.Tests\StartupPerformanceGuardTests.cs` | при необходимости — допуск на обход дерева панелей | 5 |

Публичные контракты (`StudioPalette`, `StudioBrushes`, ключи `Studio.EmptyDesigner.*`, шаблон
`Studio.EmptyDesigner.Template`, ключи `lang_designer_empty_*`) **не меняются**.

---

## 11. Риски и как их снимаем

| Риск | Снятие |
|---|---|
| Правка `PrepareLayout` ломает восстановление пользовательских раскладок (сплиты, плавающие окна) | инвариант касается только панели документов главного окна; существующие тесты раскладок и `DocumentPaneSelectionTests`/`DocumentTabsClose*` прогоняются до и после |
| Возврат панели из плавающего окна «схлопывает» сохранённую раскладку | при обнаружении панели только в плавающем окне — не переносить насильно, а создавать новую центральную панель (пользовательская раскладка плавающего окна сохраняется) |
| Ф1/Ф2 добавят заметное время старта | проверка — один обход дерева, только при подъёме раскладки; `StartupPerformanceGuardTests` |
| Удаление «фантомных» вкладок изменит поведение закрытия проекта | чистка выполняется только для вкладок без контента; тесты `CloseProjectFlowTests`, `ProjectCloseTabUnloadTests`, `DocumentTabsClose*` — обязательны |
| Заглушка в плавающем окне начнёт показываться там, где не нужна | по умолчанию выбираем «в плавающем окне заглушку не показывать» (условие `IsHostedInFloatingWindow == false`), тест 5 фиксирует |

---

## 12. Что НЕ входит в объём

- Фон поверхности WF-дизайнера, `AvalonDock_Surface`, плита панели документов — без изменений.
- Сетка под открытыми документами (в макете её видно только в пустой панели).
- Поведение сессии вкладок, `LayoutDocumentPane`, производительность WF-дизайнера.
- Перерисовка макета заглушки (клеточка, шаг, цвета) — она уже соответствует макету и принята.

---

## 13. Порядок работ и оценка

| Шаг | Содержание | Оценка |
|---|---|---|
| 0 | Заполнить таблицу этапа 0 на свежей сборке, приложить `log.txt` | 5 мин |
| 1 | Диагностика (этап 1) + прогон | 0,5 ч |
| 2 | Ф1: панель документов главного окна (этап 2) + тесты 1, 2 | 1,5-2 ч |
| 3 | Ф2: страховка после подъёма раскладки (этап 3) + тест 2 | 0,5 ч |
| 4 | Ф3/Ф4: критерий «пусто» и плавающиеся окна (этап 4) + тесты 3-5 | 1-1,5 ч |
| 5 | Приёмка (этап 6): 8 сценариев + снимки dark/light | 0,5 ч |

Итого ≈ 4-5 ч с тестами и приёмкой.

---

## 14. Что сделано

> **Причина дефекта найдена по журналу и оказалась не той, что в §2.** Этапы 1-5 (Ф1-Ф4) закрыты и
> остались в коде как страховка, но заглушку они не лечили — см. «Настоящая причина» ниже.

### Настоящая причина (по `log.txt`, строка `EmptyState:`)

```
EmptyState: panes=1, paneInMainWindow=да, children=1, visibleHost=нет
```

- `panes=1`, `paneInMainWindow=да` — панель документов **на месте**, версия В2 (§2) опровергнута;
- `visibleHost=нет` (а не «неизвестно») — тема с хостом применена, сборка свежая;
- `children=1` — **в панели есть вкладка**, поэтому триггер `Model.ChildrenCount == 0` честно прятал
  заглушку. Студия на старте сама поднимает последний проект и восстанавливает сессию, поэтому
  состояния «проекта нет вообще» в том запуске и не наступало.

Вывод: **критерий «пусто» был взят не с того уровня.** `LayoutDocumentPane.ChildrenCount` — счётчик
вкладок AvalonDock; он ненулевой и от вкладки без содержимого, и от вкладки NuGet, и от вкладки, контент
которой не состоялся. Студия же считает пустым дизайнер, у которого нет **своих** документов.

### Решение (реализовано)

| Что | Где |
|---|---|
| Критерий «в студии нет открытых документов»: `IsDesignerEmpty` = нет вкладок дизайнеров, нет редакторов кода/XAML, панель NuGet закрыта; `IsDesignerEmptyFor(designers, codeDocuments, nuGetPanelOpen)` — то же в чистом виде для стражей; `IsNuGetPanelOpen` ставит представление | `AiRpaStudio\ViewModels\MainViewModel.cs` (+ подписки на `WorkflowDesigners`/`OpenCodeDocuments` с отпиской в `Unsubscribe()`) |
| Показ заглушки: `MultiDataTrigger` с условиями `DataContext.IsDesignerEmpty == True` **и** `Model.IsHostedInFloatingWindow == False` | `AvalonDock.Themes.Metro\Theme.xaml`, `AvalonDock_ThemeMetro_DocumentPaneControlStyle` |
| Флаг панели NuGet: `SetNuGetPanelOpen(true/false)` — открытие из раскладки (`PrepareLayout`), `ShowNuGetPanel`, закрытие вкладки (`NuGetDocument_Closed`), закрытие проекта (`DetachStudioTabHandlers`) | `AiRpaStudio\Views\MainView.xaml.cs` |
| Диагностика: `HookEmptyStateDiagnostics()` подписывает на `docGroup.Children.CollectionChanged` и `PropertyChanged` модели (`IsDesignerEmpty`/`IsProjectLoaded`) — `LayoutChanged` про вкладки не знает; строка расширена полями `criterion=`, `dataContext=`, `template=`, `content=`, `hostSize=`, `tabs=[…]` | `AiRpaStudio\Views\MainView.xaml.cs` |

### Этапы 1-5 (остались как страховка)

`AiRpaStudio\Helpers\DocumentPaneLayoutGuard.cs` — весь инвариант «в главном окне есть панель
документов» в одном тестируемом месте:
`FindAllDocumentPanes` (всё дерево, включая плавающие окна), `FindMainWindowDocumentPanes`,
`EnsureMainWindowDocumentPane` (вставляет `docGroup` в центральную `LayoutDocumentPaneGroup`),
`DropContentlessDocuments` (вкладки с `Content == null` не копятся). Вызовы — в `PrepareLayout`,
`AttachPreparedLayout`, `AddCodeDocumentTab`, `DocGroupHelper.AddDocument`,
`Main.RestoreSessionState`.

### Тесты-стражи (19 в `DesignerEmptyStateTests`, все зелёные)

| Тест | Что проверяет |
|---|---|
| `EmptyStateCriterion_ResolvesFromWindowDataContext` | схема студии: `DataContext` панели документов **наследуется** от окна (менеджеру не ставится), `ContentTemplate` резолвится, заглушка видна |
| `DocumentPane_ShowsEmptyStateHost_OnlyWithoutDocuments` | живой: пустая панель → заглушка видна; документ **студии** (`OpenCodeDocuments`) → скрыта; закрыли → вернулась; `DataContext` панели = `MainViewModel` |
| `EmptyState_ShownWhenPaneHasNoVisibleDocuments` | **главный страж дефекта**: в панели вкладка без содержимого (`ChildrenCount > 0`), а в студии документов нет → заглушка **видна** |
| `EmptyStateCriterion_ComesFromStudioNotFromPaneChildren` | сеттеры, включающие `EmptyStateHost`, опираются на `DataContext.IsDesignerEmpty == True` и не на `Model.ChildrenCount` |
| `EmptyState_NotShownInFloatingWindow` | в отцепленном окне заглушки нет (`IsHostedInFloatingWindow == False`) |
| `EmptyState_ShownWhenLayoutRestoredWithoutDocumentPane`, `PrepareLayout_KeepsDocumentPaneInMainWindow` | Ф1/Ф2: раскладка без панели документов и панель в плавающем окне |
| `MainViewModel_IsDesignerEmpty_TracksStudioDocuments` | критерий следует за документами студии (код/XAML, NuGet) и сообщает о смене |
| `NuGetPanel_MarksStudioDocumentForCriterion` | вкладка NuGet помечается документом студии на открытии и снимается на закрытии/закрытии проекта |
| `DockManager_LogsEmptyStateDiagnostics` | поля диагностики и подписка `HookEmptyStateDiagnostics()` |

**Проверено красным:** при возврате `Model.ChildrenCount == 0` в теме падают 4 стража, включая живой
`EmptyState_ShownWhenPaneHasNoVisibleDocuments`; после возврата правки — 19/19 зелёные.

Сборка: `MSBuild AiRpa.sln /p:Configuration=Release` — exit 0. Смежные наборы (`ThemeXaml*`,
`ThemeAcceptance*`, `DocumentPane*`, `DocumentTabs*`, `CloseProject*`, `NuGet*`, `DockingThemeBrushes*`,
`StartupPerformance*`) — 379/381, оба падения предсуществующие (`Panel_OptionsChevronFlipsGlyphAndKeepsTransparentBackground`,
`Closed_DesignerDocument_RemovesDesignerByTag` — есть в `baseline_testrun.txt`).

Открытым остаётся этап 6 «глазами»: живой прогон студии и снимки. Ожидаемая строка журнала после
закрытия последнего файла: `EmptyState: … criterion=пусто, visibleHost=да, dataContext=MainViewModel,
template=да, content=MainViewModel, hostSize=…, tabs=[]`.

### Новый файл-страж раскладки

`AiRpaStudio\Helpers\DocumentPaneLayoutGuard.cs` (internal static, `RPA.Helpers`) — весь инвариант
«в главном окне есть панель документов» в одном месте, чтобы его можно было проверять тестами:

| Метод | Что делает |
|---|---|
| `FindAllDocumentPanes(LayoutRoot)` | все панели документов раскладки, **включая** панели плавающих окон (`LayoutRoot.Descendents()`), а не только `RootPanel`, как было |
| `FindMainWindowDocumentPanes(LayoutRoot)` | панели главного окна (`FindParent<LayoutDocumentFloatingWindow>() == null`) |
| `EnsureMainWindowDocumentPane(LayoutRoot, preferred)` | проверяет инвариант и при нарушении вставляет панель в центральную `LayoutDocumentPaneGroup` главного окна (схема `CreateDefaultLayout`); возвращает `Pane`, `Repaired`, `CreatedPane`, `PanesBefore`, `HadFloatingPane` — всё это уходит в журнал |
| `DropContentlessDocuments(LayoutDocumentPane, context)` | убирает `LayoutDocument` с `Content == null` (вариант А этапа 4) |

`preferred`-панель (`docGroup`) вставляется, только если она ещё нигде не лежит. Панель из
плавающего окна насильно не переносится — для главного окна создаётся новая панель (риск
«схлопывания» пользовательской раскладки из раздела 11 снят).

### Правки по файлам

| Файл | Что |
|---|---|
| `MainView.xaml.cs` | `PrepareLayout`: `docGroup = EnsureMainWindowDocumentPane(staging.Layout, docGroup, "PrepareLayout")` вместо `FindAllDocumentPanes(...)[0]` и `WARNING` (Ф1). `AttachPreparedLayout`: та же проверка после `dockManager.Layout = _preparedLayoutRoot` (Ф2) + подмена `docGroup` с громкой ошибкой, если панель всё же пришлось заменить. Приватный `FindAllDocumentPanes` удалён — переехал в страж. `DockManager_LayoutChanged` + `Dispatcher.BeginInvoke` после первого кадра → `LogEmptyStateDiagnostics()` |
| `MainView.xaml.cs` (диагностика) | `_emptyStateDiagnosticsSignature` (дедупликация) + `LogEmptyStateDiagnostics()` + `EmptyStateHostVisibility()` (`FindVisualChildren<LayoutDocumentPaneControl>` → `Template.FindName("EmptyStateHost")`) + `HostVisibilityText()`; строка `EmptyState: panes=N, paneInMainWindow=да/нет, children=M, visibleHost=да/нет/неизвестно` |
| `MainView.xaml.cs`, `DocGroupHelper.cs`, `Models\Main.cs` | вариант А этапа 4: `DocumentPaneLayoutGuard.DropContentlessDocuments` вызывается в `AddCodeDocumentTab`, в конце `DocGroupHelper.AddDocument` и в конце `RestoreSessionState` (`DocGroupHelper.GetInstance()?.DropContentlessDocuments()`) |
| `AvalonDock.Themes.Metro\Theme.xaml` | Ф4 (выбран вариант «в плавающем окне заглушку не показывать»): `DataTrigger` по `Model.ChildrenCount == 0` заменён на `MultiDataTrigger` с условиями `ChildrenCount == 0` **и** `Model.IsHostedInFloatingWindow == False`. Привязка `Content` хоста не менялась |
| `AiRpaStudio.Tests\DesignerEmptyStateTests.cs` | тесты 9-14 (см. ниже) + хелперы `CreateHostWindow`, `FindEmptyStateHost`, `LayoutXmlWithoutDocumentPane`, `LayoutWithoutMainWindowDocumentPane`, `DeserializeLayout`, `MethodBody` |

### Тесты-стражи (этап 5)

| План | Тест в `DesignerEmptyStateTests` | Что проверяет |
|---|---|---|
| 1 | `EmptyState_ShownWhenLayoutRestoredWithoutDocumentPane` | раскладка без `LayoutDocumentPane` (XML через `XmlLayoutSerializer`, как в `PrepareLayout`) → Ф1 вставляет `docGroup` в главное окно → панель отрисована и заглушка **видна**; повторная проверка раскладку не трогает |
| 2 | `PrepareLayout_KeepsDocumentPaneInMainWindow` | панель только в плавающем окне: `docGroup` попадает в главное окно, плавающее окно цело; если сам `docGroup` плавающий — создаётся новая панель для главного окна |
| 3 | `EmptyState_ShownWhenPaneHasNoVisibleDocuments` | `LayoutDocument` с `Content == null` убирается из панели, заглушка возвращается |
| 4 | `EmptyState_HiddenWhenNuGetDocumentOpen` | вкладка NuGet с содержимым остаётся и прячет заглушку |
| 5 | `EmptyState_NotShownInFloatingWindow` | каждый сеттер, включающий `EmptyStateHost`, обязан требовать `Model.IsHostedInFloatingWindow == False` |
| 6 | `DockManager_LogsEmptyStateDiagnostics` | вызов из `DockManager_LayoutChanged`, формат строки, дедупликация по подписи, `WARNING` удалён, `ERROR: EmptyState/` на месте |

### Отклонение от плана

Вариант **Б** этапа 4 (`Model.SelectedContent == null`) **не реализован**: в этой ветке AvalonDock
`LayoutDocumentPane._autoFixSelectedContent = true`, поэтому при непустой панели
`SelectedContent` не бывает `null` — от «фантомной» вкладки без содержимого это условие не спасает
(проверено: вкладка с `Content == null` остаётся выбранной). Поэтому взят рекомендованный
вариант **А** — студия сама не держит вкладки без содержимого (тест 3).

### Проверено

- `MSBuild AiRpa.sln /p:Configuration=Release` — 0 ошибок (exit 0).
- `vstest.console.exe AiRpaStudio.Tests\bin\Debug\net48\AiRpaStudio.Tests.dll`:
  - `DesignerEmptyStateTests` — 15/15 passed;
  - смежные наборы (`DocumentPane*`, `DocumentTabs*`, `CloseProject*`, `DocGroupHelper*`,
    `DocumentTabPolicy*`, `NuGetPanelDocumentTab*`) — 117/118 (единственное падение
    `Closed_DesignerDocument_RemovesDesignerByTag` — `NullReferenceException` в `DocClosed`,
    было и в `baseline_testrun.txt`);
  - тематические/стартовые стражи (`ThemeXaml*`, `ThemeAcceptance*`, `StartupPerformance*`,
    `DocsLocale*`, `LineEndings*`, `AvalonDockThemeBridge*`, `MainProjectRestore*`,
    `StudioSessionWiring*`, `DockingThemeBrushes*`) — 99/99 passed;
  - полный прогон обрывается известным `StackOverflowException` (то же в `baseline_testrun.txt`);
    новых падений относительно baseline нет (сравнение списков `Failed`).

Открытым остаётся этап 0/6 «глазами» (`tools\designer-ui-diagnostics\Get-UiSnapshot.ps1`,
8 сценариев приёмки): живой запуск студии и снимки — за заказчиком. Ожидаемый результат сценария
«раскладка из настроек без панели документов» уже закрыт тестом 1 и строкой
`EmptyState: panes=..., paneInMainWindow=да, ...` в `log.txt`.

---

## 15. Раунд 2. Правки не помогли: добавлено только логгирование

Дефект («проект открыт, вкладок нет — заглушки нет») после Ф1-Ф4 и перехода критерия на
`MainViewModel.IsDesignerEmpty` воспроизводится. **До выяснения причины код поведения не менялся:**
добавлены только записи в `log.txt`.

### Что теперь пишется в журнал

| Что | Где | Зачем |
|---|---|---|
| Строка `EmptyState: …` расширена полями `designers=`, `code=`, `nugetOpen=`, `dataContextIsViewModel=`, `paneControls=`, `paneControl=`, `hostedInFloatingWindow=`, `headerVisible=`, `hostIsVisible=`, `templateKey=`, `theme=` | `AiRpaStudio\Views\MainView.xaml.cs`, `LogEmptyStateState()` | показывает все входы условия показа заглушки: почему критерий `IsDesignerEmpty` не тот, доходит ли он до панели, есть ли что показать и на какой сборке темы запущена студия (`theme=MetroTheme (AvalonDock.Themes.Metro 1.0.0.0, файл 29.12 10:15)`) |
| Дедупликация по **полному** тексту строки | там же (`_emptyStateDiagnosticsSignature`) | журнал не забивается повторами, но любое изменение любого поля в него попадает |
| Снимок дополнительно: по `Activated` окна, по `DockManager.LayoutChanged`, по смене вкладок `docGroup`, по `IsDesignerEmpty`/`IsProjectLoaded` и дважды после подъёма раскладки (`Background` + `ContextIdle`) | `HookEmptyStateDiagnostics()` | ловит состояние «как видит пользователь»: вернулся в окно с пустой панелью — в журнале свежая строка |
| Строка `EmptyState: ошибка диагностики заглушки — …`, если сбор строки упал | `LogEmptyStateDiagnostics()` | диагностика не роняет студию |
| Префикс `Binding:` — ошибки WPF-привязок (`PresentationTraceSources.DataBindingSource`) | `AiRpaStudio\Logging\BindingErrorLogListener.cs`, подключение в `App()` | WPF пишет их только в окно вывода отладчика: без слушателя «условие триггера не сработало» по журналу не читается. Дедупликация + лимит 150 разных сообщений за запуск |

### Как читать ответ по журналу

| Строка в `log.txt` | Вывод |
|---|---|
| `criterion=есть документы` при `designers=0[], code=1[Main.xaml]` | критерий держит «фантомный» документ студии: заглушку прячет он, а не тема |
| `criterion=пусто`, `visibleHost=нет`, `hostedInFloatingWindow=да` | панель считается плавающей — второй `Condition` триггера не выполняется |
| `criterion=пусто`, `visibleHost=нет`, `dataContextIsViewModel=нет` | `DataContext` панели — не тот `MainViewModel`: привязка критерия не резолвится, причина в строках `Binding:` |
| `paneControls=0` / `paneControl=нет` | панель документов студии не отрисована (`docGroup` не в раскладке) |
| `templateKey=нет` / `template=нет` | хост остался без шаблона заглушки: ключ `Studio.EmptyDesigner.Template` не резолвится |
| `theme=… (файл <дата>)` старше правок | студия запущена на старой сборке темы — правки не подхватились |
| `visibleHost=да`, а на экране пусто | условие выполнено: смотреть `hostSize`, `hostIsVisible` и кисти `Studio.EmptyDesigner.*` |

### Тесты раунда 2

| Тест | Что проверяет |
|---|---|
| `BindingErrorLoggingTests.Record_WritesBindingErrorToLog_OncePerMessage` | одна и та же ошибка привязки попадает в журнал один раз |
| `BindingErrorLoggingTests.Record_KeepsMultiLineMessageInOneLogEntry` | многострочное сообщение привязки схлопывается в одну строку журнала |
| `BindingErrorLoggingTests.Record_StopsAfterLimit` | сверх лимита сообщения привязок не пишутся |
| `BindingErrorLoggingTests.Install_WritesMarkerToLog` | подключение слушателя видно в журнале |
| `BindingErrorLoggingTests.App_InstallsBindingErrorListener` | слушатель подключается один раз на старте (`App`) |
| `DesignerEmptyStateTests.EmptyStateDiagnostics_AnswerWhyStubIsHidden` | поля диагностики и снятие подписки на активацию окна при закрытии |

Проверено: `MSBuild AiRpaStudio.Tests\AiRpaStudio.Tests.csproj -t:Build` — успешно;
`vstest` по `DesignerEmptyStateTests` + `BindingErrorLoggingTests` — 25/25 passed.

---

## 15. Раунд 3 (правки не помогли — причина найдена по журналу и доказана измерениями)

### Причина

Строка `EmptyState:` из `log.txt` раунда 2 показала: условие показа выполнено полностью
(`criterion=пусто`, `visibleHost=да`, `hostIsVisible=да`, `template=да`, `content=MainViewModel`,
`dataContextIsViewModel=да`, `hostedInFloatingWindow=нет`, `paneControls=1`, `paneControl=есть`),
**но `hostSize=0x579` — у хоста заглушки нулевая ширина**. Заглушка «видима», а рисовать ей негде.

Причина — в AvalonDock, а не в теме и не в критерии:

| Шаг | Где | Что происходит |
|---|---|---|
| 1 | `AiRpaStudio\Views\MainView.xaml.cs:1172` (`documentPaneGroup.Children.Add(docGroup)`), `AiRpaStudio\Helpers\DocumentPaneLayoutGuard.cs:172` | Панель студии `docGroup` **всегда** лежит внутри `LayoutDocumentPaneGroup` (как и в раскладке `DockingManager` по умолчанию, `AvalonDock\DockingManager.cs:91`) |
| 2 | `AvalonDock\Layout\LayoutDocumentPane.cs:135-140` | `GetVisibility()`: `if (Parent is LayoutDocumentPaneGroup) return ChildrenCount > 0 && …` — **пустая панель в группе считается невидимой** |
| 3 | `AvalonDock\Layout\LayoutGroup.cs:74,204,234` | `ComputeVisibility()` вызывается при смене родителя и на каждое изменение коллекции вкладок → пустая панель сразу получает `IsVisible = false` |
| 4 | `AvalonDock\Controls\LayoutGridControl.cs:218` (и реакция на `IsVisible` — `:199`) | `Width = childModel.IsVisible ? childModel.DockWidth : new GridLength(0.0, Pixel)` → **колонка панели в группе становится 0 px** |
| 5 | `AvalonDock\Layout\LayoutDocumentPaneGroup.cs:65` | Группа при этом видима (`GetVisibility() => true`), её колонка в корневом `LayoutPanel` остаётся `1*` → на экране широкая тёмная область без содержимого (подложка `AvalonDock_Backdrop`) |
| 6 | — | `LayoutDocumentPaneControl` раскладывается в прямоугольник 0 × H → `EmptyStateHost` в шаблоне получает `ActualWidth = 0` |

Пока в панель не добавят вкладку, она `IsVisible = false`; как только открыть файл — `ChildrenCount > 0` →
колонка `1*` → вкладка появляется. Отсюда и симптом «заглушки нет, а файлы открываются».

### Измерения (пробник на живом `DockingManager` со темой Metro, после `Show()` + `UpdateLayout()`)

```
PROBE pane.parent=LayoutDocumentPaneGroup, pane.IsVisible=False, pane.ChildrenCount=0, pane.DockWidth=*
PROBE paneControl=0x578, groupControl=878x578
PROBE group.ColumnDefinitions=[0]
PROBE host=Visibility=Visible, 0x575, desired=0x168
PROBE после вкладки: pane.IsVisible=True, paneControl=878x578
```

Совпадение с журналом студии — до пикселя (`hostSize=0x579` в логе против `0x575` у хоста в пробнике:
разница — рамка/шапка панели). После добавления вкладки ширина панели восстанавливается (878).
Пробник был временным (`TempPaneProbe.cs`) и удалён после снятия показаний.

### Почему прошлые стражи этого не увидели

Все живые тесты (`DesignerEmptyStateTests`) проверяют только `host.Visibility == Visible` и
`paneControl != null`. Хост в нулевой колонке эти проверки проходит полностью: ни один страж не смотрел
ни `ActualWidth` панели/хоста, ни `docGroup.IsVisible`.

### Что добавлено в этой части (только диагностика, поведение не менялось)

| Правка | Файл |
|---|---|
| В строку `EmptyState:` добавлены поля раскладки: `paneParent=`, `paneModelVisible=`, `paneDockWidth=`, `paneSize=`, `groupSize=`, `groupOrientation=`, `groupColumnWidth=`, `hostDesired=` | `AiRpaStudio\Views\MainView.xaml.cs`, `LogEmptyStateState()` |
| `FindDocumentPaneGroupControl()` — контрол группы вокруг панели студии; `GroupCellText(...)` — длина колонки (Horizontal) или строки (Vertical) панели в группе; `DockLengthText(GridLength)` — «0px» / «1.5*» / «auto» | там же |
| Стражи: `EmptyStateDiagnostics_AnswerWhyStubIsHidden` дополнен требованиями к новым полям; новый `EmptyStateDiagnostics_MeasurePaneLayout` (наличие полей, методов и разбор `DockLengthText`) | `AiRpaStudio.Tests\DesignerEmptyStateTests.cs` |

Ожидаемая строка журнала после правки (подтверждает диагноз):

```
EmptyState: … paneParent=LayoutDocumentPaneGroup, paneModelVisible=нет, paneDockWidth=1*,
paneSize=0x579, groupSize=…x579, groupOrientation=Horizontal, groupColumnWidth=0px,
hostSize=0x579, hostDesired=0x579
```

### Проверка

`MSBuild AiRpaStudio.Tests\AiRpaStudio.Tests.csproj -t:Build` — без ошибок;
`vstest` по `DesignerEmptyStateTests` — 21/21 passed; вместе с `BindingErrorLoggingTests` — 26/26 passed.

### Следующий шаг (правка корня, ещё не делалась)

1. **Ф1.** Не схлопывать единственную панель документов в группе (`LayoutDocumentPane.GetVisibility()`:
   если панель одна в своей группе и выше по цепочке групп соседей нет — она обязана остаться видимой;
   пустая панель в **разделённой** группе схлопывается по-прежнему). Альтернатива без правки
   AvalonDock: не заворачивать `docGroup` в группу и разворачивать одиночную группу в восстановленной
   раскладке.
2. **Ф2.** Спрятать пустую полосу вкладок: в `MultiDataTrigger` показа заглушки добавить
   `Setter TargetName="HeaderBorder" Visibility="Collapsed"` и скругление плиты (в логе
   `headerVisible=да`, а макет требует «полоса вкладок отсутствует»).
3. **Ф4.** Стражи: `paneControl.ActualWidth > 100` и `host.ActualWidth > 100` в живых тестах
   (сегодня оба нулевые — это страж самого дефекта), плюс контроль «пустая панель в сплите остаётся
   схлопнутой».

---

## 16. Раунд 4. Правка корня: пустая панель документов больше не схлопывается в колонку 0 px

### Что показал журнал (подтверждение диагноза раунда 3)

```
EmptyState: panes=1, paneInMainWindow=да, children=0, criterion=пусто, visibleHost=да,
dataContext=MainViewModel, template=да, content=MainViewModel, hostSize=0x579, tabs=[],
designers=0[], code=0[], nugetOpen=нет, dataContextIsViewModel=да, paneControls=1, paneControl=есть,
hostedInFloatingWindow=нет, headerVisible=да, hostIsVisible=да, templateKey=да,
theme=MetroTheme (AvalonDock.Themes.Metro 4.70.2.0, файл 02.01 05:57),
paneParent=LayoutDocumentPaneGroup, paneModelVisible=нет, paneDockWidth=1*,
paneSize=0x582, groupSize=904x582, groupOrientation=Horizontal, groupColumnWidth=0px,
hostDesired=0x579
```

Все входы условия показа выполнены (`criterion=пусто`, `visibleHost=да`, `hostIsVisible=да`,
`template=да`, `content=MainViewModel`), а `paneModelVisible=нет` и `groupColumnWidth=0px` — ровно то,
что предсказывал раунд 3: `LayoutDocumentPaneControl` раскладывается в прямоугольник **0 × 582**,
поэтому `hostSize=0x579`. Условие выполнено, рисовать негде.

### Правка корня (Ф1)

| Файл | Что сделано |
|---|---|
| `AvalonDock\Layout\LayoutDocumentPane.cs` | `GetVisibility()` больше не сворачивает **единственную** панель документов главного окна: `HasVisibleContent() \|\| IsOnlyDocumentPaneOfMainWindow()`. Панель считается «единственной», если в `LayoutRoot.RootPanel` нет другой панели документов, которая показывает содержимое (`HasVisibleContent()`), и она сама не в плавающем окне (`IsHostedInFloatingWindow`). Пока раскладка ещё собирается (корня нет), область поиска — самый верхний доступный контейнер (`VisibilityScope()`), поэтому в разделённой группе пустая панель схлопывается как раньше |
| там же | `OnChildrenCollectionChanged()` → `UpdateSiblingsVisibility()`: смена документов панели пересчитывает видимость соседних панелей документов (иначе в разделённой группе оставалась бы «залипшая» пустая панель: её `IsVisible` никто не пересчитывал) |
| `AvalonDock.Themes.Metro\Theme.xaml` | В `MultiDataTrigger` показа заглушки добавлены `Setter TargetName="HeaderBorder" Visibility="Collapsed"` (под заглушкой полосы вкладок нет — макет требует пустую плиту; в журнале было `headerVisible=да`) и скругление плиты `ContentPanel CornerRadius="3"` |

Пустая панель в **разделённой** группе (рядом панель с документами) и панель **плавающего** окна
сворачиваются ровно как раньше — меняется только случай «единственная панель документов главного окна».

### Стражи (новые, `AiRpaStudio.Tests\DesignerEmptyStateTests.cs`)

| Тест | Что проверяет |
|---|---|
| `EmptyState_PaneWithNoDocumentsKeepsWidth` | **главный страж дефекта**, живой: панель студии в `LayoutDocumentPaneGroup` без вкладок → `pane.IsVisible == True`, `paneControl.ActualWidth > 100`, `host.ActualWidth > 100`, заглушка видна; документ студии → заглушка скрыта, ширина панели остаётся; закрыли → заглушка вернулась |
| `EmptyState_ShownWhenLayoutRestoredWithoutDocumentPane` (расширен) | к восстановленной раскладке (`ADLayout`) добавлена проверка `host.ActualWidth > 100` — тот же путь, что в студии |
| `EmptyState_EmptyPaneInSplitGroupStillCollapses` | контроль: пустая панель в разделённой группе по-прежнему схлопывается, когда соседняя показывает документ |
| `EmptyDocumentPane_StaysVisibleForTheMainWindow` | страж исходника: правило «единственная панель главного окна» и исключение плавающих окон на месте |
| `EmptyState_HidesTabStripUnderStub` | под заглушкой полоса вкладок скрыта (`TargetName="HeaderBorder"`) |

### Проверка

- **Красным (до правки):** с возвращённым `LayoutDocumentPane.cs` живой страж падает ровно теми
  значениями, что в журнале студии: `pane.IsVisible = False`, `paneControl.ActualWidth = 0.0`,
  `host.ActualWidth = 0.0`.
- **Зелёным (после правки):** `vstest` по `DesignerEmptyStateTests` + `BindingErrorLoggingTests` —
  30/30 passed.
- Смежные наборы (`ThemeXaml*`, `ThemeAcceptance*`, `DocumentPane*`, `DocumentTabs*`, `CloseProject*`,
  `NuGet*`, `DockingThemeBrushes*`, `StartupPerformance*`) — 348 тестов, 347 passed; единственное
  падение `Panel_OptionsChevronFlipsGlyphAndKeepsTransparentBackground` — предсуществующее
  (`baseline_testrun.txt`).
- `AvalonDockThemeBridge*`, `CodeDesignerTabReplacement*`, `DocGroupHelperSelection*`,
  `DocumentPaneSelection*`, `NuGetPanelDocumentTab*`, `StartupPerformanceGuard*` — 50/52;
  `Closed_DesignerDocument_RemovesDesignerByTag` предсуществующее (`baseline_testrun.txt`),
  `Panel_ComboBoxes_OpenDropDown` поодиночке проходит (флакующий UI-тест, к правке отношения не имеет).
- `MSBuild AiRpa.sln /p:Configuration=Release` — exit 0.

### Ожидаемая строка журнала после правки

```
EmptyState: … criterion=пусто, visibleHost=да, paneModelVisible=да, paneDockWidth=1*,
paneSize=<ширина>x579, groupColumnWidth=1*, hostSize=<ширина>x579, hostDesired=<ширина>x…
```

Осталось «глазами» (этап 6): запустить студию, открыть проект без вкладок и убедиться, что полотно в
клеточку с плитой-подсказкой нарисовано, а полосы вкладок над ним нет.
