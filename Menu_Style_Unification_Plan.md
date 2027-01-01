# План: единый стиль меню (эталон — контекстное меню WF-дизайнера)

Статус: **план готов к исполнению**: §1 — исследование, §2 — решения заказчика, §3 — пошаговые этапы 0–8.
Код **не менялся**: на этапе планирования правится только этот файл.
Источник стиля-эталона: снимок `C:\Users\Maxxx\Desktop\меню рпа\Безымянный2.png` (583×484, масштаб 1:1,
DPI 100 % → 1 px снимка = 1 DIP) и код `AiRpaStudio\Helpers\WfContextMenuTheme.cs`.

Область: `AiRpaStudio\Helpers\WfContextMenuTheme.cs` (эталон), `AiRpaStudio\Views\MainView.xaml`
(верхнее меню), `AiRpaStudio\Controls\ProjectManagerControl.xaml` (дерево проекта),
`AiRpaStudio\CSharpExpressionEditor\RoslynExpressionEditorInstance2.cs` (меню редактора выражений),
`AvalonDock.Themes.Metro\Theme.xaml` (меню панелей), стражи в `AiRpaStudio.Tests`,
документ-инвариант `AiRpaStudio\Docs\Designer_Variable_ContextMenu_Principles.md`.

Задача приёмки: верхнее меню выглядит **в точности** как контекстное меню WF-дизайнера; этот же стиль
переиспользуется для остальных контекстных меню проекта.

---

## 1. Исследование

### 1.1 Эталон: как нарисовано контекстное меню WF-дизайнера

Единственная точка правды — `AiRpaStudio\Helpers\WfContextMenuTheme.cs` (664 строки): ни одного
`#RRGGBB`, только `StudioPalette`. Две точки входа:

| Точка | Где | Кто пользуется |
|---|---|---|
| `WfContextMenuTheme.Apply(menu, palette)` | `WfContextMenuTheme.cs:91` | `WfDesignerTheme.RecolorEditingContextMenu` (`WfDesignerTheme.cs:395`, вызов `:407`); через неё же идёт фабрика `WfDesignerTheme.CreateEditingContextMenu` (`:369`) — меню таблиц «Переменные / Аргументы / Пространства имён» |
| `WfContextMenuTheme.Hook()` | `WfContextMenuTheme.cs:172` | `WfDesignerTheme.cs:90` (вызывается из `WfDesignerTheme.ApplyToApplication` — старт и каждая смена темы). Обработчики класса: `ContextMenuService.ContextMenuOpeningEvent` → `PrepareOpen` (темизация **до** показа) и `ContextMenu.OpenedEvent` → `Apply` (меню, открытые программно). Гейт `IsOnDesignerSurface` — только цепочка родителей/`PlacementTarget` до `DesignerView` или `System.Activities.Presentation` |

### 1.2 Спецификация стиля (по коду)

| Часть | Значение | Код |
|---|---|---|
| Поверхность меню | `palette.Surface` = **#1B1C21** | `Apply` :100 |
| Рамка меню | `palette.SeparatorStrong` = **#48484F**, 1 px | :102–103 |
| Скругление меню | `StudioPalette.MenuCornerRadius` = **6** | `CreateMenuTemplate` :360, `StudioPalette.cs:146` |
| Padding меню | **4** со всех сторон | `MenuPadding` :63 |
| Панель пунктов | свой `StackPanel` Vertical + `IsItemsHost` (без неё `ItemsPresenter` не рисует пункты) | `CreateItemsPanel` :379 |
| Тень | `HasDropShadow = false` | :107 |
| Шрифт | Roboto (`StudioFonts.UiFont`), размер `WfThemeStyles.FontSize` = **12** | :105–106, :477 |
| Пункт: раскладка | Grid, 4 колонки: `Auto(Icon)` / `*(Header)` / `Auto(InputGestureText)` / `Auto(шеврон)`; иконка `Margin 0,0,8,0` | `CreateItemStyle` :399–497 |
| Пункт: padding | **12 / 6** | :66, :69 |
| Пункт: скругление подложки | `StudioPalette.TabCornerRadius` = **4** | :417, `StudioPalette.cs:144` |
| Пункт: hover и клавиатурная подсветка | `palette.Hover` = **#333638** | триггеры :482, :487 |
| Пункт: disabled | `palette.ForegroundMuted` = **#9DA0A6** (не `Opacity`) | :492 |
| Жест клавиатуры | цвет `ForegroundMuted`, `Margin 24,0,0,0`, прижат вправо | :437–441 |
| Шеврон подменю | `Path` **5×7**, `M 0,0 L 5,3.5 L 0,7 Z`, заливка `Foreground`, колонка 3; видимость — `SubmenuArrowVisibilityConverter` по `MenuItem.Role` (`SubmenuHeader`/`TopLevelHeader`) | `CreateSubmenuArrow` :542, конвертер :633 |
| Подменю (`PART_Popup`) | Placement = Right, `AllowsTransparency`, `Focusable=false`; внутри Border (Surface + hairline `SeparatorStrong` 1 px, padding 4, radius 6) → `ScrollViewer` (`CanContentScroll`, h=Disabled, v=Auto) → `ItemsPresenter` | :445–476 |
| Разделитель | `Border` высотой 1 px, `Margin 0,4,0,4`, цвет `palette.Separator` = **#373737** | `CreateSeparatorStyle` :503 |
| Раздача стилей | `ItemContainerStyle` **снят**, работает `ItemContainerStyleSelector`: иначе `Separator` роняет открытие («Стиль, заданный для типа "MenuItem", не может применяться к типу "Separator"»). Селектор рекурсивно передаёт себя в подменю | :115–135, `MenuItemStyleSelector` :605 |
| Кэш | шаблоны/стили заморожены, кэш по палитре (`ConditionalWeakTable`), повторное применение дерево не пересоздаёт | :74–80, `MenuTheme` :574 |

### 1.3 Замеры по снимку (подтверждают эталон)

| Что мерили | Замер | По коду | Вердикт |
|---|---|---|---|
| Коробка меню | **246 × 361** (рамка x 321 и 566, y 107 и 467) | — | — |
| Рамка | 1 px, **#48484F** | `SeparatorStrong` 1 px | ✓ |
| Поверхность | **#1B1C21** (251 626 px кадра) | `Surface` | ✓ |
| Скругление | **≈6** (прямой участок верхней рамки начинается через 6 px от угла) | `MenuCornerRadius` 6 | ✓ |
| Тень | отсутствует | `HasDropShadow = false` | ✓ |
| Текст пункта | **#F1F1F1**, левый край **26 px** от внешней кромки (пункт без иконки) | 1 рамка + 4 padding меню + 12 padding пункта + 8 отступ пустой колонки иконки + 1 px свисания глифа | ✓ |
| Пункт с иконкой | иконка 16 px в 18…32 px от кромки, текст в **42 px** | + 16 + 8 | ✓ |
| Шаг пунктов по вертикали | **26 px** (Roboto 12 → строка 14 + 6 + 6) | `ItemPaddingVertical` 6 | ✓ |
| Жесты (`Ctrl+E, C`, `Del`, `F4`) | **#9DA0A6** (1430 px) | `ForegroundMuted` | ✓ |
| Шеврон подменю («Заметки», «Точка останова») | **5 × 7**, крайняя правая колонка | `CreateSubmenuArrow` | ✓ |
| Разделители | **5 шт.** (y 190, 303, 330, 357, 410), ширина **236 px** (= 246 − 2 рамки − 2×4 padding), высота 1 px | геометрия совпадает | ✓ |
| Цвет разделителей | **#757575** | `palette.Separator` = **#373737** | ✗ **см. §1.4** |
| Иконки пунктов | есть (WF отдаёт `MenuItem.Icon`) | наш шаблон их не подавляет | ✓ |

> Примечание: мелкие расхождения ≤ 4 px между замером и кодом (правый край шеврона/жеста) списываю на
> метрики глифов Roboto и округление раскладки — их стоит перепроверить на живом окне при реализации
> (§4, проверка «на глаз + пиксельный тест»).

### 1.4 Аномалия: цвет разделителя в живом рендере — #757575, а не палитра

- Геометрия разделителя совпадает с нашим шаблоном (1 px, ширина 236 px), но цвет линии — **#757575**;
  в репозитории эта константа не встречается вовсе (`git grep 757575` — пусто).
- Наш `CreateSeparatorStyle` задаёт `Separator.Background = palette.Separator` (#373737) и `Margin 0,4,0,4`.
- Значит, линию рисует не наша кисть: либо разделители WF-меню остаются на чужом/неявном шаблоне
  (`MaterialDesign2.Defaults.xaml`, в чистом процессе Aero2), либо WF задаёт `Separator.Background`
  локальным значением, которое перебивает сеттер стиля.
- Страж `WfContextMenuThemeTests.Apply_ThemesDesignerMenuWithSeparator` проверяет только
  `WfThemeStyles.IsThemed(separator.Style)`, а **цвет линии — нет**, поэтому дефект тестами не ловится.
- **Решено (§2, решение 1):** целевой цвет линии в тёмной теме — **#757575** (новый токен палитры
  `MenuSeparator`), плюс новый страж «цвет линии разделителя = токен палитры» и этап 0 (диагностика, почему
  стиль до линии не доезжает).
- **Диагноз (этап 0, закрыт).** `#757575` в репозитории действительно нет — он приходит из пакета
  `MaterialDesignThemes.Wpf` 5.4.0: `themes/materialdesigntheme.dark.baml` (ключ
  `MaterialDesign.Brush.Separator.Background`) и `themes/internal/materialdesigntheme.basethemecolors.baml`
  (`#FF757575`); `themes/materialdesign2.defaults.baml`, подключённый в `App.xaml`, объявляет стиль
  разделителя по ключу `{x:Static MenuItem.SeparatorStyleKey}` — фреймворк сам отдаёт его разделителям
  меню. Механика WPF (проверено на живом окне): `Separator` — **свой контейнер**
  (`IsItemItsOwnContainerOverride`), поэтому `ItemContainerStyleSelector` для него не спрашивается вовсе
  (у разделителя внутри `MenuItem.Items` `Style == null`), а ключевой стиль ставится только контейнерам
  собственных пунктов меню. Отсюда две дыры, через которые линия уходила в чужой цвет:
  (а) `MenuItemStyleSelector.SelectStyle` возвращал `null` для разделителя; (б) `Apply` обходил только
  верхний уровень `menu.Items` — разделитель вложенного подменю и разделитель, добавленный WF на `Opened`
  (меню наполняется уже после `Apply`), оставались без нашего стиля.
- **Сделано (этап 0):** линия рисуется прямой кистью токена `MenuSeparator` (не `TemplateBinding` на
  `Control.Background`, поэтому локальный `Background` от WF/чужого шаблона её не перекрасит); обход пунктов
  рекурсивный (подменю); селектор отдаёт стиль разделителя; подписка на
  `ItemContainerGenerator.ItemsChanged` и «последний проход» `PaintMaterialized` добирают разделители,
  добавленные после `Apply`. Стражи: расширенный `Apply_ThemesDesignerMenuWithSeparator` +
  `Apply_StylesSeparatorAddedAfterPrepareOpen` + `Apply_StylesSeparatorInNestedSubmenu` (проверено: без
  исправления все три красные).

### 1.5 Что сейчас у верхнего меню и чем оно отличается от эталона

Стили лежат локально в `MainView.xaml` → `Window.Resources`, строки **240–487**:
4 `ControlTemplate` (`MenuItemTopLevelHeaderTemplate` :246, `MenuItemTopLevelItemTemplate` :299,
`MenuItemSubmenuHeaderTemplate` :328, `MenuItemSubmenuItemTemplate` :394), неявные
`Style TargetType="MenuItem"` (:430) и `Style TargetType="Menu"` (:459).
Разметка: полоса `MenuStrip` :561–570, `<Menu>` :566–662 (три верхних пункта: Файл, Настройки,
Инструменты; «Недавние проекты» — через `ItemsSource` + inline `ItemContainerStyle` :594–601).

| Что | Верхнее меню сейчас | WF-эталон | Вердикт |
|---|---|---|---|
| Фон выпадающей панели | `Studio.MenuBackground` = **#1F2229** (`StudioBrushes.cs:208` → `palette.MenuStrip`) | `palette.Surface` **#1B1C21** | ✗ |
| Рамка панели | `Studio.ToolbarBorder` = **#373737** (`palette.Separator`) | `SeparatorStrong` **#48484F** | ✗ |
| Скругление панели | нет вообще | 6 | ✗ |
| Padding панели | `Padding=2` + `ItemsPresenter Margin=2` + лишний `ScrollViewer` | 4, без ScrollViewer | ✗ |
| Панель пунктов | неявная (из чужого словаря) | свой `StackPanel IsItemsHost` | ✗ |
| Padding пункта | нет (`Margin="8,2,8,2"` у `ContentPresenter`) | 12 / 6 | ✗ |
| Скругление подложки пункта | нет | 4 | ✗ |
| Hover пункта | `Studio.ToolbarHoverBackground` = `palette.Hover` #333638 | `palette.Hover` #333638 | ✓ |
| Disabled | `Opacity 0.5` | `ForegroundMuted` | ✗ |
| Колонка жестов (`InputGestureText`) | **в шаблоне отсутствует — жесты не показываются вообще** | есть | ✗ |
| Колонка иконок (`Icon`) | **отсутствует** | есть | ✗ |
| Шеврон подменю | `Path 4×7`, `Margin 4,0,8,0`, Fill = Foreground | 5×7, колонка 3 | ✗ |
| Подменю | Placement=Right, `HorizontalOffset=-1`, `PopupAnimation=Fade` | без анимации | ✗ (мелочь) |
| Тень | нет (`AllowsTransparency`) | нет | ✓ |
| Шрифт | `Studio.FontFamily`, `FontSize` не задан (наследует 12) | Roboto 12 явно в стиле | ≈ |
| Наведение на верхний пункт полосы | `ToolbarHoverBackground` по `IsHighlighted`/`IsOpen` | аналога нет | оставить |

Итог: из всех свойств совпадает **только цвет hover**. Остальное — другой стиль.

### 1.6 Инвентарь: все меню проекта

| # | Меню | Где | Чем рисуется сейчас | Статус |
|---|---|---|---|---|
| 1 | **Верхнее меню** (Файл / Настройки / Инструменты + подменю, «Недавние проекты») | `AiRpaStudio\Views\MainView.xaml:240-487`, разметка `:561-662` | свои XAML-шаблоны в `Window.Resources` | ✗ не эталон (§1.5) |
| 2 | **Меню WF-дизайнера** (правый клик по активности/поверхности, панель «Свойства») | `Helpers\WfContextMenuTheme.cs` через `Hook()` (`WfDesignerTheme.cs:90`) | наш код: `Apply` до показа + на `Opened` | ✓ **эталон** |
| 3 | **Меню таблиц дизайнера** (Переменные / Аргументы / Пространства имён: «Вырезать/Копировать/Вставить») | `WfDesignerTheme.cs:369`, `:395`; `Core\Services\DesignerVariableContextMenuService.cs`, `DesignerVariableContextMenuPolicy.cs`, `DesignerContextMenuState.cs` | `WfContextMenuTheme.Apply` | ✓ **эталон** |
| 4 | **Дерево проекта — 6 меню**: `TextBoxContextMenu` (:21), `ProjectContext` (:37), `ProjectFileContext` (:66), `ProjectFolderContext` (:96), `VsProjectContext` (:119), `VsProjectRootContext` (:138) | `AiRpaStudio\Controls\ProjectManagerControl.xaml`; подключение — триггеры `Style TargetType="Grid"` :328–356 и `:597`; обработчик `ContextMenu_Opened` — `ProjectManagerControl.xaml.cs:200` | **своего шаблона нет** → неявные стили `MaterialDesign2.Defaults.xaml` (в чистом процессе — Aero2) | ✗ не в теме |
| 5 | **Меню редактора C#-выражений** (Cut/Copy/Paste/Undo/Redo/Select All) | `AiRpaStudio\CSharpExpressionEditor\RoslynExpressionEditorInstance2.cs:204-273` (`CreateEditorContextMenu`, подключается `:50`) | код: `new MenuItem`, у меню **`Background = Brushes.White`** → белое меню в тёмной теме; подписи на английском | ✗ дефект |
| 6 | **Меню панелей AvalonDock** (закрыть/открепить/скрыть документ и инструмент, список документов в drop-down) | `AvalonDock.Themes.Metro\Theme.xaml:875-904` (`…DocumentPaneContextMenuStyle`), `:908-960` (`…DocumentPaneMenuItemStyle`), экземпляры `:1208`, `:1234`, drop-down `:1006-1010`; кисти — `Helpers\DockingThemeBrushes.cs` | свои XAML-шаблоны на палитре, но геометрия иная: радиус 4, padding пункта `9,4,12,4`, без жестов и иконок | ≈ тема есть, геометрия не эталон |
| 7 | **Меню чата / AI-агента** | `RPA.Chat` + пакет `AgentToolkit.Wpf` (вне репозитория, ключи `Theme.*`) | `AgentThemeManager` | вне области (`ThemeApiGuardTests`) |

Других `ContextMenu` / `MenuItem` / `<Menu>` в решении нет: проверены все `*.xaml` и `*.cs` (кроме
`bin/obj/.vs`). `RPA.CodeEditor\NativeMethods.cs` — только Win32-константа `CONTEXTMENU = 0x007B`;
`RPA.NuGet`, `LogControlLibrary`, `WorkflowHost`, `ActivitiesTracker`, `Rpa.Styles\Styles\Styles.xaml`,
`DesignerTemplate` — меню отсутствуют.

### 1.7 Стражи и тесты, которые заденет работа

| Страж | Что требует | Что придётся делать |
|---|---|---|
| `ThemeAcceptanceTests.ThemedXaml_HaveNoHardcodedColors` / `…HaveNoNamedColorAttributes` | ни одного `#RRGGBB`/именованного цвета в XAML из списка `ThemedXaml` | новые XAML — только на `Studio.*`-токенах, файлы внести в список |
| `WfContextMenuThemeTests.Sources_ContextMenuThemeUsesPaletteOnly` | в `WfContextMenuTheme.cs` обязаны быть строки `new ControlTemplate(typeof(ContextMenu))`, `ItemContainerStyle`, `Hook(`, `ContextMenu.OpenedEvent`, `ContextMenuService.ContextMenuOpeningEvent`; запрещены `#RRGGBB`, `Colors.`, `SystemColors`, `MaterialDesign.Brush`, `DropShadowEffect` | при выносе шаблонов в XAML-словарь (вариант B) страж переписывается |
| `WfContextMenuThemeTests.Sources_FactoryAndRecolorGoThroughMenuTheme` | ровно **один** вызов `WfContextMenuTheme.Apply(` в `WfDesignerTheme.cs` | не плодить вторую точку применения в дизайнере |
| `WfContextMenuThemeTests.Hook_LeavesMenusOutsideDesignerAlone` | общий проход не трогает меню вне поверхности дизайнера | гейт `IsOnDesignerSurface` сохранить; новые меню (дерево проекта, редактор выражений) применять **явно**, а не через `Hook` |
| `WfContextMenuThemeTests.RecolorEditingContextMenu_RebuildsTemplatesForNewPalette` | смена темы пересобирает шаблоны | ломается, если перейти на `DynamicResource` (вариант B) |
| `WfContextMenuThemeTests.Apply_ThemesDesignerMenuWithSeparator` | разделитель получает стиль палитры | расширить: проверять **цвет линии** (§1.4) |
| `WfContextMenuThemeTests.ProjectFile_CompilesContextMenuTheme` | файл существует и компилируется | при переименовании класса — обновить |
| `WfContextMenuThemeTests.Document_RecordsMenuTemplateInvariant` | `Docs\Designer_Variable_ContextMenu_Principles.md` содержит `WfContextMenuTheme`, «popup», «белые буквы» | документ-инвариант (13 пунктов) расширить, а не переписать |
| `MainHeaderStripsTests` | `MenuStrip` — `Studio.MenuBackground` + hairline `Studio.Separator` 0,0,0,1 | полосу меню **не трогаем** (§2, решение 2): страж остаётся без правок |
| `RecentProjectsMenuTests:24` | в `MainView.xaml` есть inline `ItemContainerStyle` с `EventSetter Click=…` для «Недавних проектов» | этот стиль обязан стать `BasedOn` эталонного стиля пункта, иначе тест падает |
| `MainMenuLocalizationTests:63` | подписи верхнего меню — только из ресурсов | разметку `<Menu>` не переписывать |
| `ThemeXamlTests:677`, `:713`, `:732` | меню панели документов AvalonDock: свои шаблоны + текст ровно в 10 px от кромки | приравнивание меню AvalonDock к эталону = переписывание этих стражей |
| `DocsLocaleGuardTests` | `.md` внутри `AiRpaStudio\Docs` — только в `ru\`/`en\` или в белом списке | этот файл лежит в корне репозитория, под правило не попадает (как остальные `*_Plan.md`) |

---

## 2. Решения заказчика (ответы на вопросы первой редакции)

| № | Вопрос | Решение | Что это значит для реализации |
|---|---|---|---|
| 1 | Цвет разделителя меню | **#757575 в тёмной теме** | Новый токен палитры `MenuSeparator` (Dark `#757575`, Light — §6, предположение `#E0E0E0`); линия разделителя рисуется **этим** токеном, а не `Separator` (#373737); плюс страж на цвет линии и диагностика, почему наш стиль до линии не доезжал (§1.4) |
| 2 | Полоса верхнего меню (`MenuStrip`) | **не трогать** | `MainView.xaml:559-570` остаётся: `Studio.MenuBackground` (#1F2229) + hairline `Studio.Separator`; `MainHeaderStripsTests` не правится |
| 3 | Верхние пункты полосы (Файл / Настройки / Инструменты) | **не трогать** | Шаблоны `MenuItemTopLevelHeaderTemplate` (:246) и `MenuItemTopLevelItemTemplate` (:299) сохраняют вид: плоский hover полосы, `ContentPresenter Margin 8,0,8,0`, `IsOpen → Hover`, disabled `Opacity 0.5`. Меняется **только внутренность `Popup`** (панель выпадающего списка) |
| 4 | Колонка жестов | **как у пунктов WF-меню без жеста** | Колонка `InputGestureText` в шаблоне пункта есть, `InputGestureText` нигде не заполняем — место зарезервировано (`Margin 24,0,0,0`), заголовок не сдвигается |
| 5 | Меню AvalonDock | **в эту же волну** | Этап 7: `Theme.xaml` (геометрия панели и пункта) + `AppSettings.ReapplyDockManagerResources` (применение к `DocumentContextMenu`/`AnchorableContextMenu`); стражи `ThemeXamlTests` обновляются (10 px → 26 px) |
| 6 | Имя класса | **`StudioMenuTheme`** | Файл `AiRpaStudio\Helpers\StudioMenuTheme.cs`, тесты `StudioMenuThemeTests.cs`, правки ссылок в `WfDesignerTheme`, `AGENTS.md`, документе-инварианте |

Следствия, зафиксированные явно:

- Стиль остаётся **код-рецептом** (вариант A первой редакции): XAML-словарь не вводим — меню WF приходят
  со своим `ItemContainerStyle`, нужен принудительный `Apply` + `ItemContainerStyleSelector`, и код-рецепт
  уже пересобирает шаблоны при смене темы.
- `StudioMenuTheme` — единственная точка оформления меню студии: `new ContextMenu` с локальными кистями
  вне неё запрещён (страж по исходникам).
- Панель и пункт получают ровно эталонную геометрию (§1.2), разделитель — цвет `MenuSeparator` (#757575).

---

## 3. Пошаговый план (этапы 0–8)

Порядок — TDD: каждый этап начинается с падающего теста и заканчивается зелёным прогоном
(`MSBuild AiRpaStudio.Tests\AiRpaStudio.Tests.csproj -t:Build`, затем
`vstest.console.exe AiRpaStudio.Tests\bin\Debug\net48\AiRpaStudio.Tests.dll` — см. корневой `AGENTS.md`).

### Этап 0. Диагностика и стражи цвета разделителя

**Цель:** закрыть §1.4 — понять, почему линия в живом меню дизайнера #757575, а не из стиля, и не дать
дефекту вернуться.

**Статус: выполнен (2026-12-31).** Диагноз — в §1.4; правки — `WfContextMenuTheme.cs`, `StudioPalette.cs`
(токен `MenuSeparator`: Dark `#757575`, Light `#E0E0E0` — минимум этапа 1, без него стражам нечем назвать
цвет), `WfDesignerTheme.cs` (`ContextMenuSeparatorBrush` → `MenuSeparator`), тесты — `WfContextMenuThemeTests.cs`
(переименование файла тестов — этап 2). Остальное из этапа 1 (алиас `Studio.MenuSeparator` в `StudioBrushes`,
`MenuSeparator_IsBrighterLineWithMockupValue`) закрыто на этапе 1 (см. ниже).

Шаги:

1. Red-тесты в `AiRpaStudio.Tests\StudioMenuThemeTests.cs`:
   - `Apply_ThemesDesignerMenuWithSeparator` — расширить: у линии (`Border` внутри `Separator`) цвет равен
     кисти токена `MenuSeparator`, а не `Separator`;
   - новый `Apply_StylesSeparatorAddedAfterPrepareOpen` — меню, темизированное `PrepareOpen`, затем в него
     добавляется `Separator` (WF наполняет меню на `Opened`): ожидается стиль и цвет палитры;
   - новый `Apply_StylesSeparatorInNestedSubmenu` — разделитель во вложенном подменю (сейчас
     `MenuItemStyleSelector` для контейнера-`Separator` возвращает `null`, и он остаётся на чужом неявном
     стиле — это дыра).
2. Починить в `StudioMenuTheme`:
   - `CreateSeparatorStyle`: линия получает **прямую кисть палитры** (`WfThemeStyles.Brush(palette.MenuSeparator)`),
     а не `TemplateBinding Control.Background` — тогда локальный `Background` от WF/MaterialDesign линию не
     перекрасит;
   - `MenuItemStyleSelector.SelectStyle`: для `Separator` (и любого не-`MenuItem` контейнера) возвращать
     `SeparatorStyle`, а не `null`;
   - `Apply`: обход пунктов **рекурсивный** (вложенные `MenuItem.Items`), а не только верхний уровень;
   - `PaintMaterialized` («последний проход» по диспетчеру): добирает уже материализованные разделители
     дерева меню и ставит им кисть `MenuSeparator` — тот же приём, что
     `WfThemeStyles.NeutralizeLightBrushes` для дерева дизайнера.
3. Если окажется, что WF-разделитель — не `System.Windows.Controls.Separator` (а свой тип), добавить в
   селектор/обход ветку по имени типа (`Type.Name` содержит `Separator`) — правило то же.

**Критерий готовности:** три теста зелёные, в живом дизайнере линия #757575.

### Этап 1. Токен палитры `MenuSeparator` (#757575)

**Статус: выполнен (2026-12-31).** Пункты 1–2 сделаны ещё на этапе 0 (иначе стражам нечем было назвать
цвет линии); здесь закрыты пункт 3 и 4 и поправлены стражи, которые этап 0 оставил красными. Правки:
`StudioBrushes.cs` — ключ `Studio.MenuSeparator` (`MenuSeparatorKey`) в `AliasKeys` и
`Set(target, MenuSeparatorKey, palette.MenuSeparator)` в `SetAliases`; `WfColorResourcesOverride.cs` —
`OverrideTokens["ContextMenuSeparatorBrush"]` → `StudioPalette.MenuSeparatorToken`; `WfDesignerTheme.cs` —
комментарий у ключа без hex-литерала (иначе `Sources_UseNoHardcodedColors` ловит `#757575` в тексте).
Тесты: новые `StudioPaletteTests.MenuSeparator_IsBrighterLineWithMockupValue` (Dark `#757575` /
Light `#E0E0E0`, chroma 0, отличен от `Separator`, порядок яркостей в обеих темах) и
`StudioBrushesTests.Apply_MenuSeparatorAlias_ComesFromPalette`; расширен
`WfDesignerThemeTests.Resources_DeclareDesignerContextMenuKeys`. Прогон: 115/115 в задетых классах,
фильтр темы (389) — те же 4 предсуществующих падения, что в `baseline_testrun.txt`.


**Файлы:** `AiRpaStudio\Helpers\StudioPalette.cs`, `StudioBrushes.cs`, `WfDesignerTheme.cs`, тесты.

Шаги:

1. `StudioPalette`: `public const string MenuSeparatorToken = "MenuSeparator";` → в `TokenNames` (не в
   `NeutralTokenNames`/`ChromeTokenNames`/`TextTokenNames` — это линия меню, а не площадь и не текст); в
   `StudioThemeColors`: параметр `Color menuSeparator` + свойство `MenuSeparator`; значения: Dark
   `Rgb(0x75, 0x75, 0x75)`, Light `Rgb(0xE0, 0xE0, 0xE0)` (см. §6).
2. `WfDesignerTheme` (словарь ключей WF, :267–275): `ContextMenuSeparatorBrush` → `colors.MenuSeparator`
   (было `colors.Separator`) — этим ключом WF красит разделители своего меню.
3. `StudioBrushes`: алиас `Studio.MenuSeparator` (ключ + в `AliasKeys` + `Set(...)` в `ApplyPalette`) —
   нужен, если разделитель придётся красить из XAML (AvalonDock).
4. Тесты: в `StudioPaletteTests` — `MenuSeparator_IsBrighterLineWithMockupValue` (Dark = #757575, chroma 0,
   светлее `Surface` и темнее `Foreground`); прогнать `BothThemes_DefineEveryToken`,
   `StateTokens_AreMonochrome`, `CornerRadii_FollowTheDesignRules`; `StudioBrushesTests.*`.

**Критерий:** токен есть в обеих темах, тесты палитры и кистей зелёные.

### Этап 2. Переименование `WfContextMenuTheme` → `StudioMenuTheme`

**Статус: выполнен (2026-12-31).** Файлы переименованы через `git mv` (история сохранена):
`AiRpaStudio\Helpers\WfContextMenuTheme.cs` → `StudioMenuTheme.cs`, `AiRpaStudio.Tests\WfContextMenuThemeTests.cs`
→ `StudioMenuThemeTests.cs`; класс — `StudioMenuTheme`. Константы частей шаблона (`MenuBorderPartName`,
`MenuItemBorderPartName`, `SubmenuArrowPartName`) не менялись. Обновлены вызовы и комментарий в
`WfDesignerTheme.cs` (:90 `Hook()`, :405 комментарий, :409 `Apply`), стражи
`Sources_ContextMenuThemeUsesPaletteOnly` (читает `Helpers\StudioMenuTheme.cs`),
`Sources_FactoryAndRecolorGoThroughMenuTheme` (одно вхождение `StudioMenuTheme.Apply(` + `Hook()`),
`ProjectFile_CompilesContextMenuTheme`, `Document_RecordsMenuTemplateInvariant`, абзац «Оформление меню…»
в `AiRpaStudio\AGENTS.md` (:218–231 и :791) и упоминания в `Docs\Designer_Variable_ContextMenu_Principles.md`
(24 вхождения); `Docs\ru`/`Docs\en` упоминаний не содержали. Критерий: `git grep WfContextMenuTheme` по
отслеживаемым файлам пуст — имя осталось только в исторических слепках legacy-csproj
(`AiRpaStudio\AiRpaStudio.csproj.bak`, `AiRpaStudio.csproj.pre-a2.bak`) и логах прогонов
(`baseline_testrun.txt`, `testrun.txt`), их не правили. Прогон: `StudioMenuThemeTests` 16/16; задетые
классы (меню/тема/палитра/кисти/локаль документации) 151/153 — падения предсуществующие
(`RuMainPage_ExistsAndLinksEveryRuFeatureDocument`, `Agents_ReferencesDocument`, оба есть в
`baseline_testrun.txt`); `ThemeAcceptanceTests` — те же 3 предсуществующих падения; полный прогон —
новых падений против `baseline_testrun.txt` нет (полный прогон, как и в baseline, обрывается
предсуществующим `StackOverflowException` на `ThemeXaml_*`).

**Файлы:** `Helpers\WfContextMenuTheme.cs` → `Helpers\StudioMenuTheme.cs` (`git mv`),
`Helpers\WfDesignerTheme.cs:90`, `:407`, `AiRpaStudio.Tests\WfContextMenuThemeTests.cs` →
`StudioMenuThemeTests.cs`, `AiRpaStudio\AGENTS.md` (абзац «Оформление меню…»),
`Docs\Designer_Variable_ContextMenu_Principles.md` (упоминания класса), ссылки в `Docs\ru`/`Docs\en` при
наличии.

Шаги: переименовать класс и файл; константы частей шаблона (`MenuBorderPartName` и др.) сохранить;
обновить стражи `Sources_*`, `ProjectFile_CompilesContextMenuTheme` (читают файл по пути) и
`Document_RecordsMenuTemplateInvariant` (строка-инвариант в документе).

**Критерий:** `git grep WfContextMenuTheme` пуст, все тесты зелёные.

### Этап 3. Разложение рецепта на переиспользуемые части + барный слой

**Статус: выполнен (2026-12-31).** Рецепт разложен на переиспользуемые части, добавлен барный слой.
`StudioMenuTheme.cs`: открытые константы геометрии (`MenuPadding` 4, `MenuCornerRadius` 6 = `StudioPalette.MenuCornerRadius`,
`ItemPaddingHorizontal` 12, `ItemPaddingVertical` 6, `ItemCornerRadius` 4 = `StudioPalette.TabCornerRadius`,
`GestureMargin` 24, `SubmenuArrowWidth` 5, `SubmenuArrowHeight` 7) и ключи ресурсов `MenuItemStyleKey` =
`Studio.MenuItemStyle`, `MenuSeparatorStyleKey` = `Studio.MenuSeparatorStyle`; фабрики `MenuPanel(palette)`,
`MenuItemsPanel`, `MenuItemStyle`, `MenuSeparatorStyle`, `MenuItemStyleSelector` (все возвращают те же
кэшированные на палитру объекты, что и меню); `ApplyBar(Menu, palette)` — селектор ставится не на `Menu`, а на
каждый пункт первого уровня, поэтому шапки полосы сохраняют свои XAML-шаблоны, а выпадающие пункты, вложенные
подменю и разделители получают эталон (`ApplyItems` → `ApplyChildren(..., keepItemStyles)`), палитра полосы
помнится в `BarApplied`, поэтому поздние пункты и разделители добираются тем же хуком
`ItemContainerGenerator.ItemsChanged`; `PublishResources(palette)` / `PublishResources(dictionary, palette)`
кладёт стили пункта и разделителя в ресурсы (вызов — в `WfDesignerTheme.ApplyToApplication`, после
`WfColorResourcesOverride.ApplyPalette`). Рамка панели меню и подменю строится одной фабрикой
`CreatePanelFactory` (кисти палитры вместо `TemplateBinding`: локальный `Background` от WF/чужого шаблона
плиту не перекрасит) и той же геометрией, что у живой `MenuPanel`. Вложенный селектор стиля переименован в
`MenuContainerStyleSelector` (имя `MenuItemStyleSelector` занято фабрикой). Тесты (`StudioMenuThemeTests`, 9
новых): `ApplyBar_KeepsBarHeaderTemplates`, `ApplyBar_StylesDropdownItemsAndSeparators`,
`ApplyBar_StylesNestedSubmenu`, `ApplyBar_StylesItemsAddedAfterApply`,
`ApplyBar_KeepsRecentProjectsInlineStyle` (стиль-обёртка `BasedOn` эталона с `EventSetter Click` не снят,
контейнеры рисуются эталонным шаблоном, `Click` срабатывает), `Factories_ShareOneThemePerPalette`,
`PublishResources_PublishesItemAndSeparatorStyles`, `MenuPanel_MatchesSharedGeometry`,
`RenderedMenu_MatchesMenuPanelGeometry` (живое меню против `MenuPanel` и констант). Прогон:
`StudioMenuThemeTests` 25/25; задетые классы (меню/тема/палитра/кисти/локаль) 205/210 — 5 падений
предсуществующие (`Agents_ReferencesDocument`, `StartupAndTheme_WireStudioFonts`,
`AcceptanceChecklist_LivesInThemePlanAppendix`, `AgentsMd_DocumentsSemanticBrushesAndChecklist`,
`ThemePlan_IsMarkedAsFinished`); полный прогон обрывается тем же предсуществующим `StackOverflowException`,
новых падений против `baseline_testrun.txt` нет. `MainView.xaml` не менялся — это этап 4.

**Файл:** `AiRpaStudio\Helpers\StudioMenuTheme.cs`.

Шаги:

1. Выделить внутренние фабрики (ими пользуются и меню, и бар, и тесты):
   - `MenuPanel(palette)` — `Border`: `Surface`, `SeparatorStrong` 1 px, радиус `MenuCornerRadius` 6,
     padding `MenuPadding` 4;
   - `MenuItemsPanel` (StackPanel Vertical + `IsItemsHost`);
   - `MenuItemStyle(palette)` — 4 колонки, padding 12/6, подложка radius 4, hover/`IsHighlighted` → `Hover`,
     disabled → `ForegroundMuted`, жест `ForegroundMuted` + `Margin 24,0,0,0`, шеврон 5×7;
   - `MenuSeparatorStyle(palette)` (этап 0 + токен этапа 1);
   - `MenuItemStyleSelector`.
2. Открытые константы геометрии (`internal const`), чтобы XAML-панель и тесты сверялись с одним
   источником: `MenuPadding = 4`, `MenuCornerRadius = 6`, `ItemPaddingHorizontal = 12`,
   `ItemPaddingVertical = 6`, `ItemCornerRadius = 4`, `GestureMargin = 24`, `SubmenuArrowWidth = 5`,
   `SubmenuArrowHeight = 7`.
3. `Apply(ContextMenu, palette, explicitPalette)` — как сейчас, плюс рекурсия и селектор этапа 0.
4. **`ApplyBar(Menu, palette)`** — новый вход для верхней полосы: `ItemContainerStyleSelector` ставится
   **не на `Menu`**, а на каждый пункт первого уровня (у него свои дети). Поэтому шапки полосы сохраняют
   XAML-шаблоны (решение 3), а выпадающие пункты, вложенные подменю и разделители получают эталонный стиль.
5. `PublishResources(palette)` — кладёт в `Application.Resources` ключи `Studio.MenuItemStyle` и
   `Studio.MenuSeparatorStyle` (для `BasedOn="{DynamicResource …}"` в XAML); вызывается из
   `WfDesignerTheme.ApplyToApplication` (старт + каждая смена темы).

**Критерий:** `ApplyBar` покрыт тестами (пункты первого уровня сохраняют свой шаблон, дети и разделители —
эталонные; вложенное подменю; «Недавние проекты» с `BasedOn`).

### Этап 4. Верхнее меню на общий стиль
**Статус: выполнен (2026-12-31).** Выпадающая панель верхнего меню — на эталоне:
`MenuItemTopLevelHeaderTemplate` получил `Border x:Name="MenuPanel"` (`Studio.Surface` + `Studio.SeparatorStrong`
1 px, радиус 6, padding 4), `ItemsPresenter` — без `Margin`, `ScrollViewer CanContentScroll` оставлен;
`MenuItemSubmenuHeaderTemplate` и `MenuItemSubmenuItemTemplate` удалены, из неявного `Style TargetType="MenuItem"`
ушли дефолтный сеттер `Template` и триггеры ролей `SubmenuHeader`/`SubmenuItem` (остались `TopLevelHeader` /
`TopLevelItem`, вид шапок полосы не менялся); `<Menu>` получил `x:Name="MainMenu"`, «Недавние проекты» —
`x:Name="RecentProjectsMenuItem"`. Code-behind: новый `MainView.ApplyMainMenuTheme()` (вызовы в
`MainView_Loaded` и `ReapplyWorkflowControlThemes`) — `StudioMenuTheme.ApplyBar(MainMenu, StudioPalette.Active)`
плюс пересборка контейнерного стиля «Недавних проектов». **Отступление от плана (п. 4):**
`BasedOn="{DynamicResource Studio.MenuItemStyle}"` в XAML невозможен — `Style.BasedOn` не
`DependencyProperty`, разбор XAML падает («DynamicResourceExtension может быть задан только для
DependencyProperty», проверено), поэтому объявленный в XAML стиль (сеттеры `Header`/`ToolTip` + `EventSetter
Click`) остался без базы, а эталонную базу подставляет код: `StudioMenuTheme.Rebase` собирает обёртку
`BasedOn` эталонного стиля текущей палитры и переносит в неё сеттеры и обработчики; обёртка пересобирается на
каждой смене темы, так что «Недавние проекты» переходят на новую палитру. Из объявленного стиля ушёл
дублирующий сеттер `Foreground` (его даёт база). `PublishResources` остаётся: ключи `Studio.MenuItemStyle` /
`Studio.MenuSeparatorStyle` доступны XAML-панелям через `{StaticResource}`. Тесты (`StudioMenuThemeTests`,
5 новых): `MainMenu_DropdownPanelMatchesSharedGeometry`, `MainMenu_SubmenuItemsUseStudioStyle`,
`MainMenu_KeepsBarTemplates`, `MainMenu_RecentProjectsStyleBasedOnStudioItemStyle`,
`Rebase_WrapsDeclaredStyleOnStudioItemStyle`. Прогон: `StudioMenuThemeTests` 30/30; задетые стражи
(`MainHeaderStripsTests`, `MainMenuLocalizationTests`, `RecentProjectsMenuTests`, `ThemeAcceptanceTests`,
`MainTitleBarTests`, `WindowCornerTests`, `CloseProjectWiringTests`) 70/73 — 3 падения предсуществующие
(`ThemeAcceptanceTests`); полный прогон обрывается тем же предсуществующим `StackOverflowException`, новых
падений против `baseline_testrun.txt` нет (27 падений, все из базовых 57).



**Файлы:** `AiRpaStudio\Views\MainView.xaml` (240–487, 561–662), `MainView.xaml.cs` (`MainView_Loaded`,
`ReapplyWorkflowControlThemes` :346).

Шаги (XAML):

1. В `MenuItemTopLevelHeaderTemplate` (:246) заменить внутренность `Popup`: `Border` с
   `Background="{DynamicResource Studio.Surface}"`, `BorderBrush="{DynamicResource Studio.SeparatorStrong}"`,
   `BorderThickness="1"`, `CornerRadius="6"`, `Padding="4"`; внутри `ScrollViewer CanContentScroll="True"`
   (оставляем — как в подменю эталона; на геометрию не влияет и спасает длинный список «Недавние проекты»)
   и `ItemsPresenter` **без** `Margin` (сейчас `Margin="2"`). Панели дать `x:Name="MenuPanel"` — для тестов.
2. Удалить `MenuItemSubmenuHeaderTemplate` (:328–392) и `MenuItemSubmenuItemTemplate` (:394–427).
3. В неявном `Style TargetType="MenuItem"` (:430) убрать дефолтный сеттер `Template` и триггеры
   `SubmenuHeader`/`SubmenuItem`; оставить `Foreground`, `Background`, `SnapsToDevicePixels` и триггеры
   `TopLevelHeader`/`TopLevelItem`. Внешний вид шапок полосы не меняется (решение 3).
4. «Недавние проекты» (:594–601): inline-стиль получает `BasedOn="{DynamicResource Studio.MenuItemStyle}"`;
   сеттеры `Header`/`ToolTip` и `EventSetter Click` остаются. Резерв, если `DynamicResource` в `BasedOn` не
   развяжется: строить этот стиль в code-behind от `MenuItemStyle`.
5. `Style TargetType="Menu"` (:459) и полоса `MenuStrip` (:559–570) — **без изменений** (решение 2).

Шаги (code-behind): дать `<Menu>` имя (`x:Name="MainMenu"`); в `MainView_Loaded` и в
`ReapplyWorkflowControlThemes()` вызвать `StudioMenuTheme.ApplyBar(MainMenu, StudioPalette.Active)`.

**Тесты:** `MainMenu_DropdownPanelMatchesSharedGeometry` (атрибуты панели в XAML против констант этапа 3),
`MainMenu_SubmenuItemsUseStudioStyle`, `MainMenu_KeepsBarTemplates` (шапки полосы — прежние шаблоны),
`MainMenu_RecentProjectsStyleBasedOnStudioItemStyle`; остаться зелёными `MainHeaderStripsTests`,
`MainMenuLocalizationTests`, `RecentProjectsMenuTests`, `ThemeAcceptanceTests`.

**Критерий:** выпадающее меню в тёмной теме попиксельно как эталон: Surface #1B1C21, hairline #48484F,
радиус 6, padding 4, пункт 12/6, текст в 26 px от кромки, шеврон 5×7, пустая колонка жестов.

### Этап 5. Дерево проекта (6 меню)
**Статус: выполнен (2026-12-31).** Шесть меню дерева проекта — на эталоне. `ProjectManagerControl` получил
`internal static readonly string[] ContextMenuKeys` (список ключей — один источник и для применения темы, и для
стража) и `internal void ApplyMenuTheme()`: обходит шесть ключей через `TryFindResource` и вызывает
`StudioMenuTheme.Apply(menu, StudioPalette.Active)` (палитра по умолчанию `StudioPalette.Dark`, если активная
ещё не выбрана). Тему ставит сам контрол — подписка на `Loaded` в конструкторе (меню объявлены ресурсами
контрола, то есть один экземпляр на все узлы дерева) и вызов из `MainView.ReapplyWorkflowControlThemes()` на
каждой смене темы. `ContextMenu_Opened` не менялся: видимость пунктов по-прежнему решает
`ProjectTreeMenuRules`; общий проход `StudioMenuTheme.Hook` эти меню не трогает (гейт `IsOnDesignerSurface`
остался как был). Тесты (`StudioMenuThemeTests`, 3 новых): `ProjectTreeMenu_AllMenusUseStudioStyle` (6/6: наш
`Template`, `ItemContainerStyleSelector`, `HasDropShadow = false`, кисти `Surface` / `Foreground` /
`SeparatorStrong`, пункты — эталонный стиль с hover = `Hover` и текстом = `Foreground`, разделители — стиль
разделителя; плюс стражи по исходникам: `StudioMenuTheme.Apply(` в `ApplyMenuTheme`, `Loaded +=` в конструкторе,
вызов из `ReapplyWorkflowControlThemes`), `ProjectTreeMenu_KeepsItemVisibilityRules` (меню `ProjectFileContext`
с `PlacementTarget.Tag = FSNode("project.json")`: правило прячет «Открыть», «Открыть в VS» и «Удалить файл»,
оставляет «Открыть в редакторе кода» и «Открыть содержащую папку», эталонный стиль пунктов сохраняется),
`ProjectTreeMenu_SwitchesPalette` (тёмная → светлая: стиль пункта, кисти меню и метка палитры пересобираются).
Проверено красным: с закомментированной подпиской `Loaded` все три падают. Прогон: `StudioMenuThemeTests` 33/33;
задетые стражи (`MainHeaderStripsTests`, `MainMenuLocalizationTests`, `RecentProjectsMenuTests`,
`ThemeAcceptanceTests`, `ProjectTreeCodeEditorMenuTests`, `VsProjectContextMenuTests`, `ProjectConversionMenuTests`,
`ProjectManagerThemeTests`, `ThemeApiGuardTests`, `VisualTreeWalkTests`, `ProjectAddFileFeatureTests`,
`DocsLocaleGuardTests`, `ErrorWindowTests`, `NuGetProjectIntegrationTests`) — 162 теста, 4 падения, все
предсуществующие (`ThemeAcceptanceTests` ×3 и `DocsLocaleGuardTests.RuMainPage_ExistsAndLinksEveryRuFeatureDocument`);
полный прогон обрывается тем же предсуществующим `StackOverflowException`: 27 падений, все из
`baseline_testrun.txt` (новых нет).



**Файлы:** `AiRpaStudio\Controls\ProjectManagerControl.xaml.cs`, `MainView.xaml.cs`.

Шаги: добавить `internal void ApplyMenuTheme()` — находит все 6 меню (`TextBoxContextMenu`,
`ProjectContext`, `ProjectFileContext`, `ProjectFolderContext`, `VsProjectContext`, `VsProjectRootContext`
через `FindResource`) и вызывает `StudioMenuTheme.Apply(menu, StudioPalette.Active)`; вызывать из `Loaded`
контрола и из `ReapplyWorkflowControlThemes()`; `ContextMenu_Opened` (:200) оставить как есть (видимость
пунктов по `ProjectTreeMenuRules`), при желании продублировать `Apply` для страховки.

**Тесты:** `ProjectTreeMenu_AllMenusUseStudioStyle` (6/6: наш `Template`, `ItemContainerStyleSelector`,
hover = `Hover`, текст = `Foreground`), `ProjectTreeMenu_KeepsItemVisibilityRules`,
`ProjectTreeMenu_SwitchesPalette`.

**Критерий:** ни одно меню дерева не остаётся белым/системным в тёмной теме.

### Этап 6. Меню редактора C#-выражений

**Статус: выполнен (2026-12-31).** Меню редактора выражений — на эталоне. `CreateEditorContextMenu` стал
`internal static` (состав меню не зависит от инстанса редактора, поэтому страж собирает его напрямую, не
поднимая Roslyn-хост); локальный сеттер `Background` белой кистью убран, `using System.Windows.Media`
удалён (других кистей в файле нет). Подписи русские — «Вырезать», «Копировать», «Вставить», «Отменить»,
«Повторить», «Выделить всё»; `Command`-привязки и колонка `InputGestureText` (`Ctrl+X` … `Ctrl+A`)
сохранены. Тему ставит новый `ApplyStudioMenuTheme(contextMenu)` → `StudioMenuTheme.Apply(menu,
StudioPalette.Active ?? StudioPalette.Dark)`: вызов из фабрики и повторно в `OnTextAreaContextMenuOpening`
перед `IsOpen = true` (меню создаётся один раз на инстанс, а тема может смениться при открытом
документе). Общий проход `StudioMenuTheme.Hook` это меню не видит: оно открывается кодом
(`e.Handled = true`) и живёт в popup. Тесты (`StudioMenuThemeTests`, 3 новых): `ExpressionEditorMenu_UsesStudioStyle`
(шаблон, `ItemContainerStyleSelector`, `HasDropShadow = false`, `Surface` / `Foreground` / `SeparatorStrong`,
радиус 6, padding 4, пункт 12/6, метка палитры, 6 пунктов с эталонным стилем, русские подписи, жесты,
`Command` на месте; рендер: за буквами `Surface`, текст — токены палитры), `ExpressionEditorMenu_SwitchesPalette`
(тёмная → светлая), страж по исходнику `ExpressionEditorMenu_SourcesGoThroughMenuTheme` (нет белой кисти,
единственный `new ContextMenu`, `ApplyStudioMenuTheme` в фабрике и перед показом, `StudioMenuTheme.Apply`
в одной точке, русские подписи). Проверено красным: с закомментированным вызовом в фабрике падают оба
рантайм-теста. Прогон: `StudioMenuThemeTests` 36/36, задетые классы темы 152/152, полный прогон — 23
падения, все из `baseline_testrun.txt`.


**Файл:** `AiRpaStudio\CSharpExpressionEditor\RoslynExpressionEditorInstance2.cs` (:204–273).

Шаги: убрать `Background = Brushes.White`; `StudioMenuTheme.Apply(contextMenu, StudioPalette.Active)` в
`CreateEditorContextMenu` и повторно в `OnTextAreaContextMenuOpening` (:126) — тема может меняться; подписи
сделать русскими, как в остальных меню студии («Вырезать», «Копировать», «Вставить», «Отменить»,
«Повторить», «Выделить всё»; ключи ресурсов — по желанию, см. §6).

**Тесты:** `ExpressionEditorMenu_UsesStudioStyle`, страж по исходнику (нет `Brushes.White`; `new ContextMenu`
только через тему).

**Критерий:** меню редактора выражений — эталонного вида, в обеих темах читаемо.

### Этап 7. Меню AvalonDock (в этой же волне)

**Статус: выполнен (2026-12-31).** Меню панелей AvalonDock — на геометрии и цветах эталона.
`AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle`: скругление панели `4 → 6`, `Padding 0 → 4`, и рамка
панели отдаёт его содержимому через `Padding="{TemplateBinding Padding}"` — без этой привязки сеттер был
бы мёртвым: `MenuBorder` это `Border`, а не `ContextMenu`, и `Control.Padding` в шаблон сам не
транслируется (проверено раскладкой в тесте). `AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle`:
`Padding 9,4,12,4 → 20,6,12,6` (12 px эталонного пункта + 8 px пустая колонка иконки эталона) и
`ItemBorder.CornerRadius = 4`; сеттеры `HeaderTemplate`, `HeaderTemplateSelector`, `Command` не тронуты,
hover `AvalonDock_Hover` и disabled `AvalonDock_ForegroundMuted` уже совпадали с эталоном.
`AppSettings.ReapplyDockManagerResources` → новый `ApplyDockManagerMenuTheme(theme)`:
`StudioMenuTheme.Apply(_dockManager.DocumentContextMenu, palette)` и `…AnchorableContextMenu` (null-guard
внутри `Apply`: меню приходит из темы Metro только после применения шаблона `DockingManager`; пункты
статические, поэтому `Command`-привязки, значки и правила видимости сохраняются). Список документов
(`ContextMenuEx` из шапки панели) — только XAML-геометрия, как и планировалось (он data-bound).
**Отступление от плана (п. 5):** стражи ждут **25 px** суммы сеттеров (1 рамка + 4 панель + 20 пункт), а не
26 px: 26 px на снимке эталона — это 25 px сеттеров плюс 1 px свисания глифа, поэтому сравнение идёт по
одному и тому же измерению (у эталонного пункта `StudioMenuTheme` сумма тоже 25: 1 + 4 + 12 + 8). Стражи
переименованы по смыслу: `ThemeXaml_DocumentPaneMenuTextStartsAtStudioMenuInset` (сумма сеттеров),
`DocumentPaneMenu_TextStartsAtStudioMenuInset` (материализация, `TransformToAncestor`), новый
`DocumentPaneMenu_GeometryMatchesStudioMenu` (уже материализованные `MenuBorder` — радиус 6 и padding 4,
`ItemBorder.CornerRadius` 4, padding пункта 20/6 против констант `StudioMenuTheme`, плюс ключи палитры
`AvalonDock_Surface` / `_SeparatorStrong` / `_Foreground`). Проверено красным: с `Padding` пункта
`9,4,12,4` и радиусом панели 4 падают все три стража этапа. Прогон: `ThemeXamlTests` 23/23,
`StudioMenuThemeTests` + `DockingThemeBrushesTests` + `ThemeXamlTests` 76/76 (в `DockingThemeBrushesTests`
добавлен страж по исходнику `AppSettings_DockContextMenusGoThroughStudioMenuTheme`), сборка Release/Debug через
MSBuild без ошибок. `AGENTS.md` обновлён: абзац про шеврон и меню документов (числа 10 px → 25/26 px,
новые имена стражей) и абзац про кисти AvalonDock (контекстные меню панелей). Документ-инвариант и
ручной чеклист приёмки — этап 8.

**Файлы:** `AvalonDock.Themes.Metro\Theme.xaml`, `AiRpaStudio\Models\AppSettings.cs`
(`ReapplyDockManagerResources`), `AiRpaStudio.Tests\ThemeXamlTests.cs`.

Шаги:

1. `AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle` (:875): `CornerRadius 4 → 6`, `Padding 0 → 4`
   (рамка `AvalonDock_SeparatorStrong` 1 px и `AvalonDock_Surface` уже совпадают с палитрой).
2. `AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle` (:908): `Padding 9,4,12,4 → 20,6,12,6` (текст встаёт
   в те же 26 px: 1 рамка + 4 панель + 20 + свисание глифа), подложке `ItemBorder` — `CornerRadius 4`;
   сеттеры `HeaderTemplate`, `HeaderTemplateSelector`, `Command` **сохраняются** (иначе drop-down теряет
   пункты); hover `AvalonDock_Hover` = `Hover` и disabled `AvalonDock_ForegroundMuted` уже эталонные.
3. `AppSettings.ReapplyDockManagerResources`: `StudioMenuTheme.Apply(_dockManager.DocumentContextMenu, palette)`
   и `…AnchorableContextMenu` (пункты статические, `Command`-привязки сохраняются) — с null-guard: меню
   появляется после применения шаблона.
4. `ContextMenuEx`-drop-down (список документов, `Theme.xaml:1006-1010`) — **только XAML-геометрия** из
   пп. 1–2: `StudioMenuTheme.Apply` к нему не применять, он data-bound (`Command` через конвертер
   `ActivateCommandLayoutItemFromLayoutModelConverter`, `HeaderTemplate` из менеджера).
5. Стражи: `ThemeXamlTests:713` и `:732` — ожидание 10 px → 26 px; `:677` и `:689-692` остаются (свои
   шаблоны на месте); новый `DocumentPaneMenu_GeometryMatchesStudioMenu`.

**Критерий:** меню панелей и список документов — той же геометрии и цвета, что эталон.

### Этап 8. Документы и приёмка

Шаги:

1. `AiRpaStudio\Docs\Designer_Variable_ContextMenu_Principles.md` — раздел «Единый стиль меню студии» и
   инвариант 14: единственная точка — `StudioMenuTheme`; точки применения (`WfDesignerTheme` — дизайнер,
   `MainView` — верхняя полоса, `ProjectManagerControl` — дерево, `RoslynExpressionEditorInstance2` —
   редактор выражений, `AppSettings` — AvalonDock); разделитель — токен `MenuSeparator`; барный слой и что
   в нём не меняется.
2. `AiRpaStudio\AGENTS.md` — переписать абзац про `WfContextMenuTheme` (имя, точки применения, токен
   разделителя меню).
3. Ручной чеклист приёмки: тёмная и светлая тема; три подменю + вложенные + «Недавние проекты»; смена темы
   с открытым меню; меню дизайнера (сверка со снимком `Безымянный2.png`); дерево проекта (все 6); меню
   редактора выражений; меню панелей AvalonDock и список документов.
4. Полный прогон тестов (MSBuild + vstest) — 0 падений.

---

## 4. Что НЕ меняется (зафиксировано решениями 2 и 3)

- `MenuStrip` — `Studio.MenuBackground` (#1F2229) + hairline `Studio.Separator`
  (`MainView.xaml:559-570`, `MainHeaderStripsTests` без правок).
- Верхние пункты полосы: `MenuItemTopLevelHeaderTemplate` (:246, включая hover/`IsOpen`/disabled) и
  `MenuItemTopLevelItemTemplate` (:299) — визуально те же; правится только внутренность `Popup`.
- `Style TargetType="Menu"` (:459) — горизонтальная панель полосы.
- Разметка пунктов верхнего меню и её локализация (`MainMenuLocalizationTests`, `RecentProjectsMenuTests`).
- Меню дизайнера WF и меню таблиц — уже эталон (меняются только имя класса и цвет разделителя).
- Гейт `IsOnDesignerSurface` и страж `Hook_LeavesMenusOutsideDesignerAlone`: общий проход по-прежнему не
  трогает меню вне поверхности дизайнера; новые меню применяются **явно** из своих владельцев.

---

## 5. Тесты (сводка, TDD: red → green)

| Этап | Тесты |
|---|---|
| 0 | `StudioMenuThemeTests`: `Apply_ThemesDesignerMenuWithSeparator` (расширить цветом линии), `Apply_StylesSeparatorAddedAfterPrepareOpen`, `Apply_StylesSeparatorInNestedSubmenu` |
| 1 | `StudioPaletteTests.MenuSeparator_IsBrighterLineWithMockupValue`; зелёные `BothThemes_DefineEveryToken`, `StateTokens_AreMonochrome`, `CornerRadii_FollowTheDesignRules`, `StudioBrushesTests.*` |
| 2 | `StudioMenuThemeTests.Sources_*`, `ProjectFile_CompilesContextMenuTheme`, `Document_RecordsMenuTemplateInvariant` (пути и имена) |
| 3 | `StudioMenuThemeTests.ApplyBar_*`: шапки не тронуты, дети эталонные, вложенные подменю, разделители, «Недавние проекты» |
| 4 | `MainMenu_DropdownPanelMatchesSharedGeometry`, `MainMenu_SubmenuItemsUseStudioStyle`, `MainMenu_KeepsBarTemplates`, `MainMenu_RecentProjectsStyleBasedOnStudioItemStyle`; зелёные `MainHeaderStripsTests`, `MainMenuLocalizationTests`, `RecentProjectsMenuTests`, `ThemeAcceptanceTests` |
| 5 | `ProjectTreeMenu_AllMenusUseStudioStyle`, `ProjectTreeMenu_KeepsItemVisibilityRules`, `ProjectTreeMenu_SwitchesPalette` |
| 6 | `ExpressionEditorMenu_UsesStudioStyle` + страж по исходнику |
| 7 | `ThemeXamlTests.ThemeXaml_DocumentPaneMenuTextStartsAtStudioMenuInset` и `.DocumentPaneMenu_TextStartsAtStudioMenuInset` (10 px → 25 px: те же 26 px чернил, что на снимке эталона), `DocumentPaneMenu_GeometryMatchesStudioMenu` |
| 8 | полный прогон тестов + ручной чеклист |

---

## 6. Открытые мелочи (старт не блокируют)

1. **Светлая тема для `MenuSeparator`**: предлагаю `#E0E0E0` (композит дефолтного разделителя
   MaterialDesign на белом — тот же приём, что дал #757575 в тёмной). Если нужно иное значение — одна
   строка в `StudioPalette.cs` + тест.
2. **Подписи меню редактора выражений**: по умолчанию русские (как в дереве проекта); ключи локализации —
   по желанию.
3. **`ScrollViewer` в панели выпадающего списка верхнего меню** оставляем (как в подменю эталона): на
   геометрию не влияет, спасает длинный список «Недавние проекты».
4. **AvalonDock `MenuItemEx`**: можно добавить пустую колонку иконки (16 + 8) вместо `Padding.Left = 20` —
   визуально то же; в плане заложен padding 20.

---

## 7. Что сделано

| Дата | Что |
|---|---|
| 2026-12-31 | §1 «Исследование»: эталон и его спецификация по коду, замеры снимка (583×484), расхождения верхнего меню, инвентарь всех меню проекта (7 позиций), список задетых стражей. Код не менялся. |
| 2026-12-31 | §2 «Решения заказчика» (6 ответов), §3 «Пошаговый план» (этапы 0–8), §4 «Что не меняется», §5 сводка тестов, §6 открытые мелочи. Код не менялся: правки только в этом файле. |
| 2026-12-31 | **Этап 0 выполнен.** Диагноз §1.4: `#757575` — делитель MaterialDesign (`materialdesigntheme.dark.baml`, стиль по ключу `MenuItem.SeparatorStyleKey` из `materialdesign2.defaults.baml`), а `Separator` — свой контейнер, поэтому селектор стиля для него не спрашивают и разделители вложенных подменю и добавленные на `Opened` оставались без нашего стиля. Правки: токен `MenuSeparator` (Dark `#757575` / Light `#E0E0E0`) в `StudioPalette`, `WfDesignerTheme.ContextMenuSeparatorBrush` → `MenuSeparator`, в `WfContextMenuTheme` — линия рисуется прямой кистью токена (не `TemplateBinding`), рекурсивный обход пунктов и подменю, стиль разделителя в `MenuItemStyleSelector`, подписка на `ItemContainerGenerator.ItemsChanged` и «последний проход» `PaintMaterialized` для поздних разделителей. Тесты: расширен `Apply_ThemesDesignerMenuWithSeparator` (цвет линии + палитра стиля), новые `Apply_StylesSeparatorAddedAfterPrepareOpen` и `Apply_StylesSeparatorInNestedSubmenu`; без исправления все три красные. Прогон: 100/103 в задетых классах (3 падения — предсуществующие `ThemeAcceptanceTests`: `AcceptanceChecklist_LivesInThemePlanAppendix`, `AgentsMd_DocumentsSemanticBrushesAndChecklist`, `ThemePlan_IsMarkedAsFinished`), полный прогон — новых падений против `baseline_testrun.txt` нет. |
| 2026-12-31 | **Этап 1 выполнен.** Алиас `Studio.MenuSeparator` в `StudioBrushes` (ключ `MenuSeparatorKey` + `AliasKeys` + `SetAliases`), `WfColorResourcesOverride.OverrideTokens["ContextMenuSeparatorBrush"]` → `StudioPalette.MenuSeparatorToken` (стража `OverrideTokens_AgreeWithDesignerThemePalette`), комментарий в `WfDesignerTheme` без hex-литерала (стража `Sources_UseNoHardcodedColors`). Тесты: новые `StudioPaletteTests.MenuSeparator_IsBrighterLineWithMockupValue` (Dark `#757575` / Light `#E0E0E0`, chroma 0, отличен от `Separator`, порядок яркостей в обеих темах) и `StudioBrushesTests.Apply_MenuSeparatorAlias_ComesFromPalette`; расширен `WfDesignerThemeTests.Resources_DeclareDesignerContextMenuKeys`. Прогон: 115/115 в задетых классах, фильтр темы (389) — те же 4 предсуществующих падения, что в `baseline_testrun.txt`. |
| 2026-12-31 | **Этап 2 выполнен.** `git mv`: `Helpers\WfContextMenuTheme.cs` → `Helpers\StudioMenuTheme.cs`, `AiRpaStudio.Tests\WfContextMenuThemeTests.cs` → `StudioMenuThemeTests.cs`; класс `WfContextMenuTheme` → `StudioMenuTheme`, константы частей шаблона сохранены. Обновлены `WfDesignerTheme.cs` (:90, :405, :409), стражи `Sources_ContextMenuThemeUsesPaletteOnly`, `Sources_FactoryAndRecolorGoThroughMenuTheme`, `ProjectFile_CompilesContextMenuTheme`, `Document_RecordsMenuTemplateInvariant`, `AGENTS.md` и `Designer_Variable_ContextMenu_Principles.md`. `git grep WfContextMenuTheme` по отслеживаемым файлам пуст (остались только слепки legacy-csproj `*.bak` и логи прогонов). Прогон: `StudioMenuThemeTests` 16/16, задетые классы 151/153 (оба падения предсуществующие), полный прогон — новых падений против `baseline_testrun.txt` нет. |
| 2026-12-31 | **Этап 3 выполнен.** Рецепт разложен на переиспользуемые части: открытые константы геометрии (`MenuPadding` 4, `MenuCornerRadius` 6, `ItemPaddingHorizontal` 12, `ItemPaddingVertical` 6, `ItemCornerRadius` 4, `GestureMargin` 24, `SubmenuArrowWidth` 5, `SubmenuArrowHeight` 7), ключи ресурсов `Studio.MenuItemStyle` / `Studio.MenuSeparatorStyle`, фабрики `MenuPanel` / `MenuItemsPanel` / `MenuItemStyle` / `MenuSeparatorStyle` / `MenuItemStyleSelector` (кэш тот же, что у меню), рамка панели меню и подменю — одна фабрика `CreatePanelFactory` с кистями палитры (без `TemplateBinding`). Новый барный слой `ApplyBar(Menu, palette)`: селектор ставится на каждый пункт первого уровня (шапки полосы сохраняют XAML-шаблоны), рекурсия `ApplyItems` → `ApplyChildren(..., keepItemStyles)`, палитра полосы в `BarApplied` и тот же хук `ItemContainerGenerator.ItemsChanged` для поздних пунктов; `PublishResources` кладёт эталонные стили в ресурсы (`WfDesignerTheme.ApplyToApplication`). Вложенный селектор переименован в `MenuContainerStyleSelector`. Тесты: 9 новых (`ApplyBar_*` — 5, `Factories_ShareOneThemePerPalette`, `PublishResources_PublishesItemAndSeparatorStyles`, `MenuPanel_MatchesSharedGeometry`, `RenderedMenu_MatchesMenuPanelGeometry`); `StudioMenuThemeTests` 25/25, задетые классы 205/210 (5 падений предсуществующие), новых падений против `baseline_testrun.txt` нет. |
| 2026-12-31 | **Этап 4 выполнен.** Верхнее меню — на общем стиле: панель выпадающего списка `Border x:Name="MenuPanel"` (`Studio.Surface`, `Studio.SeparatorStrong` 1 px, радиус 6, padding 4), `ItemsPresenter` без `Margin`, `ScrollViewer CanContentScroll` оставлен; шаблоны `MenuItemSubmenuHeaderTemplate`/`MenuItemSubmenuItemTemplate` удалены, неявный `Style TargetType="MenuItem"` оставляет только роли шапок полосы (`TopLevelHeader`/`TopLevelItem`), вид полосы не менялся; `<Menu x:Name="MainMenu"`, «Недавние проекты» — `x:Name="RecentProjectsMenuItem"`. `MainView.ApplyMainMenuTheme()` (из `MainView_Loaded` и `ReapplyWorkflowControlThemes`) вызывает `StudioMenuTheme.ApplyBar(MainMenu, StudioPalette.Active)` и пересобирает контейнерный стиль «Недавних проектов» через новый `StudioMenuTheme.Rebase` — `BasedOn="{DynamicResource …}"` в XAML невозможен (`Style.BasedOn` не `DependencyProperty`), поэтому стиль остался объявленным в XAML без базы, а базу (эталон текущей палитры) подставляет код на каждой смене темы; дублирующий сеттер `Foreground` из объявленного стиля убран. Тесты: 5 новых в `StudioMenuThemeTests` (`MainMenu_DropdownPanelMatchesSharedGeometry`, `MainMenu_SubmenuItemsUseStudioStyle`, `MainMenu_KeepsBarTemplates`, `MainMenu_RecentProjectsStyleBasedOnStudioItemStyle`, `Rebase_WrapsDeclaredStyleOnStudioItemStyle`); `StudioMenuThemeTests` 30/30, задетые стражи 70/73 (3 падения предсуществующие), новых падений против `baseline_testrun.txt` нет. |
| 2026-12-31 | **Этап 5 выполнен.** Шесть меню дерева проекта — на эталоне: `ProjectManagerControl.ContextMenuKeys` (6 ключей: `TextBoxContextMenu`, `ProjectContext`, `ProjectFileContext`, `ProjectFolderContext`, `VsProjectContext`, `VsProjectRootContext`) и `ApplyMenuTheme()` (`TryFindResource` → `StudioMenuTheme.Apply(menu, StudioPalette.Active)`), вызов из `Loaded` контрола и из `MainView.ReapplyWorkflowControlThemes()`; `ContextMenu_Opened` и правило видимости `ProjectTreeMenuRules` не менялись, гейт `IsOnDesignerSurface` общего прохода тоже. Тесты (3 новых): `ProjectTreeMenu_AllMenusUseStudioStyle` (6/6: `Template`, `ItemContainerStyleSelector`, `Surface`/`Foreground`/`SeparatorStrong`, hover `Hover`, текст `Foreground`, разделители), `ProjectTreeMenu_KeepsItemVisibilityRules` (правило видимости на `FSNode(project.json)` + стиль сохранён), `ProjectTreeMenu_SwitchesPalette`; проверено красным (без подписки `Loaded` все три падают). Прогон: `StudioMenuThemeTests` 33/33, задетые стражи 162 (4 падения предсуществующие), полный прогон — 27 падений, все из `baseline_testrun.txt`. |
| 2026-12-31 | **Чистка стражей удалённых документов.** Каталог `dev-docs` (в т.ч. `Vs2026_Theme_Plan.md`) удалён из репозитория коммитом `6ff9af2`, поэтому убраны стражи, которые его требовали: `ThemeAcceptanceTests.ThemePlan_IsMarkedAsFinished`, `AcceptanceChecklist_LivesInThemePlanAppendix`, `AgentsMd_DocumentsSemanticBrushesAndChecklist` (в шапке класса — пояснение, почему их больше нет). В `DocsLocaleGuardTests.RuMainPage_ExistsAndLinksEveryRuFeatureDocument` рабочие планы и разборы дефектов в `ru/` (`agenttoolkit-integration-plan.md`, `loose-xaml-root-property-bug.md`, `nuget-legacy-reference-regression-plan.md`) вынесены в `DevOnlyRuDocs` — справкой они не являются, ссылки из `ru\index.md` страж с них не требует; проверка битых ссылок по-прежнему идёт по всем `.md` в `ru/`. Прогон: `ThemeAcceptanceTests` + `DocsLocaleGuardTests` 21/21, полный прогон — 23 падения, все из `baseline_testrun.txt` (было 27). |
| 2026-12-31 | **Этап 7 выполнен.** Меню панелей AvalonDock — на эталоне: `AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle` — скругление панели 6, `Padding` панели 4 плюс `Padding="{TemplateBinding Padding}"` на `MenuBorder` (без привязки сеттер панели на раскладку не влиял: `MenuBorder` — `Border`, а не `ContextMenu`); `AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle` — `Padding 20,6,12,6` (12 px пункта + 8 px пустая колонка иконки) и `ItemBorder.CornerRadius 4`, сеттеры `HeaderTemplate` / `HeaderTemplateSelector` / `Command` сохранены. `AppSettings.ReapplyDockManagerResources` → `ApplyDockManagerMenuTheme(theme)` (`StudioMenuTheme.Apply` к `DocumentContextMenu` и `AnchorableContextMenu`, null-guard внутри `Apply`; список документов `ContextMenuEx` остаётся на собственных шаблонах темы). Стражи `ThemeXamlTests`: `ThemeXaml_DocumentPaneMenuTextStartsAtStudioMenuInset` и `DocumentPaneMenu_TextStartsAtStudioMenuInset` (ожидание 10 px → 25 px; отклонение от плана: 26 px снимка = 25 px сеттеров + 1 px свисания глифа), новый `DocumentPaneMenu_GeometryMatchesStudioMenu` (материализация против констант `StudioMenuTheme`). Проверено красным (3 падения), прогон: `ThemeXamlTests` 23/23, задетые классы 56/56. `AGENTS.md` обновлён (числа, имена стражей, контекстные меню панелей). |


| 2026-12-31 | **Этап 6 выполнен.** Меню редактора C#-выражений — на эталоне: `RoslynExpressionEditorInstance2.CreateEditorContextMenu` стал `internal static`, убран локальный сеттер `Background` белой кистью (вместе с ним — ставший ненужным `using System.Windows.Media`), подписи переведены на русские («Вырезать», «Копировать», «Вставить», «Отменить», «Повторить», «Выделить всё»), `Command` и `InputGestureText` не менялись; новый `ApplyStudioMenuTheme(contextMenu)` → `StudioMenuTheme.Apply(menu, StudioPalette.Active ?? StudioPalette.Dark)` вызывается из фабрики и повторно в `OnTextAreaContextMenuOpening` перед `IsOpen = true`. Тесты (`StudioMenuThemeTests`, 3 новых): `ExpressionEditorMenu_UsesStudioStyle`, `ExpressionEditorMenu_SwitchesPalette`, `ExpressionEditorMenu_SourcesGoThroughMenuTheme`; проверено красным (с закомментированным вызовом в фабрике падают оба рантайм-теста). Прогон: `StudioMenuThemeTests` 36/36, задетые классы темы 152/152, полный прогон — 23 падения, все из `baseline_testrun.txt` (новых нет). |

| 2026-12-31 | **Внеплановая волна: меню панели «Log».** В контроле логов меню не было вовсе — у ячеек строки и у полей ввода WPF показывал СВОЁ меню (`TextBoxBase` строит его, когда `ContextMenu` не задан), и рисовали его шаблоны `MaterialDesign2.Defaults.xaml` (светлая плашка с тенью, подсветка от `Foreground`). Теперь у панели свои меню на эталоне: `LogControlLibrary\Controls\LogViewerControl.xaml` — `LogMenuContextMenuStyle` (рамка `Surface`, hairline `SeparatorStrong` 1 px, скругление 6, padding 4, `HasDropShadow=False`, своя панель пунктов с `IsItemsHost`), `LogMenuItemStyle` (сетка 4 колонки: иконка с отступом 8, заголовок, жест `Margin 24,0,0,0` цветом `ForegroundMuted`, padding 12/6, скругление подложки 4, hover и `IsHighlighted` = `Hover`, недоступный пункт `ForegroundMuted`) и `LogMenuSeparatorStyle` (линия 1 px, `Margin 0,4,0,4`, токен `MenuSeparator`); меню `LogCellContextMenu` (ячейки строки: «Копировать» ⌃C и «Выделить всё» ⌃A — штатные команды `TextBox` с `CommandTarget=PlacementTarget`, разделитель, «Копировать всё» — команда панели) и `LogTextContextMenu` (поля ввода: «Вырезать/Копировать/Вставить/Выделить всё»). Привязаны сеттерами `ContextMenu` в `LogCellTextBoxStyle`/`LogInputTextBoxStyle`; `ItemContainerStyle` не используется (стиль пункта задан каждому пункту явно — иначе `Separator`, будучи своим контейнером, роняет открытие меню), а `DataContext` (команды `ViewModel`) меню получает кодом: `BindMenuDataContext()` в конструкторе `LogViewerControl.xaml.cs`. Панель — сторонняя сборка без ссылки на `RPA.Helpers`, поэтому эталон продублирован в XAML на ключах `Studio.*` (как меню AvalonDock), а совпадение чисел с константами `StudioMenuTheme` стережёт тест. Новый `AiRpaStudio.Tests\LogPanelMenuThemeTests.cs` (8 тестов): исходники (`Xaml_DeclaresStudioMenuStylesAndBothMenus`, `Xaml_MenuPanelAndItemUseStudioTokens`, `Xaml_TextFieldsUseStudioMenusInsteadOfSystemOne`, `Sources_CellMenuGetsViewModelForItsCommands`), сверка геометрии с эталоном (`MenuGeometry_MatchesStudioMenuTheme`) и живая раскладка в обеих темах (`Hosted_CellMenuIsStudioMenu`, `Hosted_CellMenuFollowsThemeSwitch`, `Hosted_InputFieldsUseStudioMenuWithStandardCommands`). Проверено красным: с закомментированным сеттером `ContextMenu` у ячеек падают три стража. Прогон: `LogPanelMenuThemeTests` 8/8; тематические наборы (`LogPanelThemeTests`, `LogAndChatThemeTests`, `StudioMenuThemeTests`, `ThemeXamlTests`, `StudioBrushesTests`, `StudioPaletteTests`) 114/114; `ThemeAcceptanceTests` + `ThemeApiGuardTests` + `StudioFontTests` 32/33 — падение `StudioFontTests.StartupAndTheme_WireStudioFonts` предсуществующее (в репозитории нет `RPA.Chat\Themes\ChatFonts.cs`). Документы: абзац «Контекстные меню панели» в `AiRpaStudio\AGENTS.md`. |
| 2026-12-31 | **Уточнение по панели «Log».** Проверка в окружении приложения (словари `MaterialDesign2.Defaults.xaml`, кисти `Studio.*` в ресурсах приложения, установленный `StudioMenuTheme.Hook()`) подтвердила: поле «Поиск по тексту сообщений» и поле «Макс. записей» уже получают `LogTextContextMenu` (плита `#1B1C21`, скругление 6, padding 4, пункт 12/6, подсветка `Hover`, разделитель `MenuSeparator`), то есть прежний вид меню в поиске объясняется устаревшей сборкой — `AiRpaStudio\bin\Release\LogControlLibrary.dll` был от 07:46, до правок; полная сборка `AiRpa.sln /p:Configuration=Release` выполнена (0 ошибок), обе конфигурации содержат новые стили. Заодно к эталону приведён выпадающий список фильтра по виду лога: `LogComboBoxStyle` — панель со скруглением 6 и padding 4, `LogComboBoxItemStyle` — пункт 12/6 с подложкой 4 (было радиус 0, padding 0, пункт 6/4). Стражи: `LogPanelMenuThemeTests.Xaml_ComboDropdownMatchesStudioMenuGeometry` и `..._Hosted_ComboDropdownMatchesStudioMenuGeometry` (сверка с константами `StudioMenuTheme`); проверено красным. Прогон: `LogPanelMenuThemeTests` 10/10, `LogPanelMenuThemeTests` + `LogPanelThemeTests` + `LogAndChatThemeTests` + `ThemeAcceptanceTests` 45/45. |
| 2026-12-31 | **Панель «Log»: правый клик и фокус (найдено по замечанию приёмки «меню в поиске старое»).** Замер в живом контроле: меню поля поиска и ячеек уже эталонное (`LogTextContextMenu`/`LogCellContextMenu`), но **без фокуса в поле все пункты `ApplicationCommands` недоступны** (`IsEnabled = false`, текст `ForegroundMuted`) — правый клик в WPF фокуса не переносит, а команды «Вырезать/Копировать/Вставить/Выделить всё» у `TextBox` работают только у поля с клавиатурным фокусом. Меню выглядело целиком серым. Вторая причина, почему правки «не доезжали»: `AiRpaStudio\bin\Debug\LogControlLibrary.dll` оставался от 09:50 (до правок) — сборка не могла его перезаписать (`MSB3027: file is locked by Microsoft Visual Studio (21244), RPA (35448)`), то есть при запущенной студии пересборка не обновляет DLL. Правки: `LogViewerControl.xaml.cs` — подписка в конструкторе на `FrameworkElement.ContextMenuOpeningEvent` и `OnTextContextMenuOpening` (переносит фокус в поле, ставит каретку в точку клика, если ничего не выделено; выделение не сбрасывается), `FindField` ищет `TextBox` вверх по визуальному дереву и не падает на не-Visual `OriginalSource`. Стражи (`LogPanelMenuThemeTests`, 13 тестов): `Sources_RightClickMovesFocusIntoField`, `Hosted_SearchFieldRightClickMakesItsMenuItemsAvailable`, `Hosted_CellRightClickMakesCopyAvailable` (поднимают `ContextMenuOpening` так же, как WPF перед показом меню, — рефлексией, конструктор аргументов внутренний); проверено красным (до правки все три падали). Сборка debug/release — exit 0, `AiRpaStudio\bin\Debug\LogControlLibrary.dll` обновлён (10:00, содержит и меню, и фикс фокуса). Прогон: `LogPanelMenuThemeTests` 13/13, набор (`LogPanelThemeTests`, `LogAndChatThemeTests`, `StudioMenuThemeTests`, `ThemeAcceptanceTests`) 84/84. |
| 2026-12-31 | **Меню панели «Log»: причина «старого меню» найдена — подмена меню тулкитом.** Симптом: после любых пересборок и чисток `bin`/`obj` меню панели оставалось «старым». Разбор снимка (198×108): плашка **#252526**, рамка 1 px **#3F3F46**, три пункта «Вырезать ⌃X / Копировать ⌃C / Вставить ⌃V» без разделителя и без «Выделить всё» — это палитра и состав меню AgentToolkit, а не эталона (`Surface` #1B1C21 / `SeparatorStrong` #48484F, 4 пункта + разделитель). Причина в `Agent.Toolkit.Wpf`: `Agent.Toolkit.Wpf.Theming.TextBoxContextMenuTheme.EnsureInstalled()` вешает обработчик класса на `TextBoxBase.ContextMenuOpeningEvent` (и `PasswordBox`) и делает `if (ReadLocalValue(ContextMenuProperty) == UnsetValue) control.ContextMenu = BuildMenu(control)`, где `BuildMenu` — меню из `ApplicationCommands.Cut/Copy/Paste` на `Theme.Panel`/`Theme.Border`. Наши меню задавались **сеттерами стиля** (`LogCellTextBoxStyle`/`LogInputTextBoxStyle`) — локального значения они не создают, а в `DataTemplate` ячеек значение атрибута вообще шаблонное (`SharedDp`), поэтому `ReadLocalValue` пуст. Итог: меню панели затиралось при каждом правом клике, и пересборка ничего не меняла. Правки: `LogViewerControl.xaml` — у полей тулбара меню задано атрибутом `ContextMenu="{StaticResource LogTextContextMenu}"` (локальное значение), у ячеек — тоже атрибутом (документирующая роль + стражи); `LogViewerControl.xaml.cs` — новый `EnsureStudioMenu(TextBox)` и вызов из `OnTextContextMenuOpening` (экземплярный обработчик идёт после обработчика класса и возвращает полю наше меню локальным значением). Стражи (`LogPanelMenuThemeTests`, 17 тестов): `Xaml_LogFieldsSetTheirMenuAsAttribute`, `Hosted_SearchFieldMenuIsLocalValue`, `Hosted_CellMenuSurvivesAgentToolkitOverride`, `Sources_RightClickRestoresStudioMenuWhenForeignThemeReplacesIt`. Проверено красным: без вызова `EnsureStudioMenu` падает `Hosted_CellMenuSurvivesAgentToolkitOverride`, а пробник с настоящим `EnsureInstalled()` даёт `Items.Count 3` вместо 4 (меню тулкита вместо нашего). Прогон: `LogPanelMenuThemeTests` 17/17; тематические наборы (`LogPanelThemeTests`, `LogAndChatThemeTests`, `StudioMenuThemeTests`, `ThemeAcceptanceTests`, `ThemeXamlTests`, `StudioBrushesTests`, `StudioPaletteTests`) 124/124. Документ: абзац «Меню панели и AgentToolkit» в `AiRpaStudio\AGENTS.md`. |

