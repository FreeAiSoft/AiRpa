# План: фон панели «Свойства активности» (снимок `Снимок.PNG`, 357×481)

Статус: **выполнено** (этапы 1–2 + стражи; вариант (A) этапа 2.3 — разделители строк не рисуются;
см. §4 «Что сделано»).
Область: нативный инспектор свойств WF (`PropertyInspectorView`) — `AiRpaStudio\Helpers\WfDesignerTheme.cs`,
`AiRpaStudio\Helpers\PropertyWindowStyleHelper.cs`, стражи в `AiRpaStudio.Tests`.

Жалоба приёмки: «местами фон не тот» — светлее плиты панели выглядят полоса с именем типа
(`System.Activities.ActivityBuilder`), полоса подписи категории («Прочее»), жёлоб слева от категории и
швы между строками свойств.

---

## 1. Диагноз (по пикселям снимка + по живому дереву `PropertyInspectorView`)

Палитра тёмной темы: `Surface #1B1C21`, `SurfaceAlt #2E2E2F`, `Separator #373737`,
`SeparatorStrong #48484F`, `Hover #333638`, `Selected #404046`, `Foreground #F1F1F1`,
`ForegroundMuted #9DA0A6`. Полоса заголовка док-панели (`#272A33`) и зазор под панелями
(`#141519`) — это AvalonDock, к панели «Свойства» отношения не имеют и на снимке верны.

Подсчёт по снимку: `Surface` — 135 155 px (плита панели), `SurfaceAlt` — **15 811 px** (≈9 % кадра).
Все `SurfaceAlt`-зоны объясняются одним ключом WF:

| Зона снимка | Пиксели | Элемент WF (проверено на живом `WorkflowDesigner`) | Чем красится |
|---|---|---|---|
| Полоса имени типа (`System.Activities.ActivityBuilder`) | y 29..54 (26 px) | `PropertyInspector` → `Border` → `Grid` → `StackPanel` → `Border` + `Grid` вокруг `TextBlock #_typeLabel` | `PropertyInspectorPaneBrushKey` |
| Полоса подписи категории («Прочее») | y 86..104 (19 px) | `CiderCategoryContainer` → `Expander #PART_MainExpander` → `Grid #PART_BasicSection` → `Grid #ExpandedHeader` → `Rectangle` | `PropertyInspectorPaneBrushKey` |
| Жёлоб 13 px слева от категории | x 3..15, y 86..144 | `CategoryList #_categoryList` → `Grid` → `Rectangle` (13 px) | `PropertyInspectorPaneBrushKey` |
| Швы 1 px между строками и под последней строкой | y 123, y 144 | та же `_categoryList` → `Grid` → `Rectangle` (пластина за строками, ~349 px) | `PropertyInspectorPaneBrushKey` |

Причина одна: `AiRpaStudio\Helpers\WfDesignerTheme.cs:279`

```csharp
Add(values, WorkflowDesignerColors.PropertyInspectorPaneBrushKey, colors.SurfaceAlt);
```

Ключ `PropertyInspectorPaneBrushKey` — это «плита под контентом инспектора»: WF использует её и для
полосы имени типа, и для подписи категории, и для жёлоба, и как подложку под строками свойств.
Студия отдаёт ему `SurfaceAlt` (#2E2E2F) — отсюда все четыре зоны на снимке.

Почему сами строки при этом тёмные (`Surface`): их плиту рисует не WF, а студия —
`PropertyWindowStyleHelper.ApplyValueEditors` (`:694`) ставит `expander.Background = surface`
(у WF по умолчанию `Expander.Background = #FFFFFF`). Швы между строками — это 1 px пластины
`PropertyInspectorPaneBrushKey`, который выглядывает из-под строк.

Второй факт, важный для правок: **полоса имени типа и подпись категории — не `Border`/`Grid` с
`Background`, а `Rectangle.Fill`** (подпись категории и жёлоб). Локальными `Background` у `Control`
их не перекрасить — только ключом WF либо явным `Rectangle.Fill`.

---

## 2. Этапы работ

### Этап 1. Убрать `SurfaceAlt` из инспектора (одна строка)

`AiRpaStudio\Helpers\WfDesignerTheme.cs:279`:

```csharp
Add(values, WorkflowDesignerColors.PropertyInspectorPaneBrushKey, colors.Surface);
```

Проверено пробником (реальный `WorkflowDesigner` + `ActivityBuilder`, палитра студии, рендер панели
в PNG): после правки пикселей `SurfaceAlt` в отрендеренной панели **0** (до правки — все четыре зоны
из таблицы §1). Других потребителей ключа в шаблоне инспектора нет: `PropertyInspectorPaneBrushKey`
встречается ровно в четырёх зонах — полоса имени типа (`Border` + `Grid`), полоса подписи категории,
жёлоб 13 px и пластина за строками.

Следствие, которое надо принять сознательно: вместе с полосами исчезают и швы 1 px между строками
свойств (они были той же пластиной). Поэтому этап 2 возвращает структуру, но уже «правильными»
кистями (`Separator`), а не подложкой.

### Этап 2. Вернуть структуру: hairline'ы вместо цветных полос

1. **Подпись категории.** Новый проход в `PropertyWindowStyleHelper` (рядом с `ApplySeparators`,
   `:474`), например `ApplyCategoryHairlines(DependencyObject)`:
   для каждого `Grid` с `Name == "ExpandedHeader"` добавлять последним ребёнком
   `Rectangle { Height = 1, Fill = Separator, VerticalAlignment = Bottom, IsHitTestVisible = false,
   Name = "StudioHairline" }` с `Grid.SetColumnSpan/SetRowSpan` по размерам сетки.
   Идемпотентность: если ребёнок с таким именем уже есть — не добавлять (повторный
   `SetPropertyStyles` приходит из `Attach`/`LayoutUpdated`, `:524`/`:624`).
   Проверено: hairline рисуется (`#373737` под подписью категории, y=73 в пробнике).
2. **Полоса имени типа.** Снизу её уже отделяет `Border` панели инструментов
   (`PropertyInspectorBorderBrushKey` = `Separator`), поэтому после этапа 1 полоса сливается с плитой
   и остаётся одна волосяная линия. Если на живой панели линия «съедается» — добить тем же приёмом:
   у `Border` вокруг `#_typeLabel` выставить `BorderThickness = 0,0,0,1`, `BorderBrush = Separator`
   (элемент ищется от `TextBlock #_typeLabel` вверх по визуальному дереву).
3. **Швы между строками свойств — решение по приёмке (два варианта):**
   - **(A, рекомендуется)** разделители строк не рисовать вовсе: панель однотонная (`Surface`),
     hairline'ы только между блоками (имя типа / категория) — как в остальных панелях студии.
   - **(B)** если разделители строк нужны: `PropertyContainer` — это `Control`, и его шаблон
     `BorderThickness`/`BorderBrush` **не уважает** (проверено: hairline не появился). Значит либо
     1 px `Rectangle` в `StackPanel` строк (WF пересоздаёт строки при скролле/развороте категории →
     тот же идемпотентный проход из `Attach`), либо `DrawingBrush` в `Background` строки — оба
     варианта требуют прогона пробника.
   - Вариант «перекрасить пластину за строками в `Separator`» **отвергнуть**: проверено на
     `Sequence` (строки не покрыты фоном `Expander`) — вместо швов получаются сплошные полосы
     `#373737` высотой в строку.

### Этап 3. Мелочи рядом (по желанию приёмки)

1. `expander.Background = surface` (`:694`) — оставить, но дописать в комментарии, что на этом
   держится плита строк (WF по умолчанию белый): иначе при рефакторинге вернётся «белая панель».
2. Подпись категории (`PropertyInspectorCategoryCaptionTextBrushKey` = `ForegroundMuted`): после
   «сплющивания» полосы категория читается только начертанием — проверить на живой панели; если
   граница блоков теряется, в `ApplyFont` (`:503`) добавить подписи категории `Foreground` и/или
   `FontWeight = SemiBold`.
3. Шапку панели (AvalonDock: `#272A33`, зазор `#141519`, рамка `#48484F`) не трогать — по макету.

### Этап 4. Стражи (TDD: тест первым, red → green)

1. `AiRpaStudio.Tests\WfDesignerThemeTests.Resources_DeclarePropertyInspectorKeys` (`:96`): добавить
   `PropertyInspectorPaneBrushKey == palette.Surface` — это и есть страж «в инспекторе нет
   `SurfaceAlt`».
2. `AiRpaStudio.Tests\WfThemeTests.cs` (секция F-03): синтетическое дерево с `Border`+`Grid` вокруг
   `TextBlock #_typeLabel` и `Grid #ExpandedHeader` с `Rectangle`:
   - `PropertyHelper_TypeLabelBandStaysOnSurface` — фон полосы = `Surface`;
   - `PropertyHelper_CategoryHeaderGetsHairline` — в `#ExpandedHeader` ровно один `StudioHairline`,
     `Fill == Separator`, `Height == 1`, повторный `SetPropertyStyles` второй не добавляет;
   - `PropertyHelper_HairlineDoesNotChangeSignature` — `ComputeSignature` до/после одинаков
     (`Rectangle` — не `Control` и не `TextBlock`), иначе `Attach`/`LayoutUpdated` зациклится.
3. Живая проверка: перенести пробник из `tmp\Inspect-PropertyPanel6.ps1` и
   `tmp\Render-PropertyPanel*.ps1` в `tools\designer-ui-diagnostics\probe` (сейчас пробник
   `DesignerThemeProbe` инспектор не смотрит вовсе). Критерий приёмки: `SurfaceAlt`-пикселей в
   отрендеренной панели 0, hairline под подписью категории есть.

---

## 3. Вне объёма (найдено по пути)

1. Внизу снимка (y 478..480, ниже зазора док-панелей) видна светлая полоса `#F2F2F2` и тёмная
   `#27373F` слева — это уже **не** панель «Свойства», а верх соседней док-панели. Завести отдельной
   задачей (снимок не даёт определить, какая именно панель).
2. Комбобоксы строк (enum-значения) в инспекторе темизируются отдельно
   (`WfVisualTreeThemer.ThemeComboBoxes`, правка F-03) — эта задача их не касается.
3. Живой пробник на реальном дизайнере показал, что `PropertyContainer` создаётся и для `Sequence`;
   если вариант (B) этапа 2 будет принят, пробник надо прогнать и на `Sequence`, и на `ActivityBuilder`
   (разные раскладки категорий).

---

## Приложение: чем проверялось (итог — `tools\designer-ui-diagnostics\Inspect-PropertyPanel.ps1`, черновики в `tmp\` в git не попадают)

- `tmp\Inspect-PropertyPanel6.ps1` — поднимает `WorkflowDesigner`, выбирает корень
  (`Selection.SelectOnly`), подставляет каждому ключу `WorkflowDesignerColors.PropertyInspector*`
  свой опознавательный цвет и печатает визуальное дерево `PropertyInspectorView`
  (`Type #Name bg=… fill=… WxH`).
- `tmp\Render-PropertyPanel.ps1` / `…8.ps1` / `…9.ps1` — то же с палитрой студии + `RenderTargetBitmap`
  и построчным разбором пикселей: до правки `#2E2E2F` в полосах/жёлобе/швах, после `Pane → Surface`
  `SurfaceAlt`-пикселей 0, hairline `#373737` под подписью категории.

---

## 4. Что сделано

| Правка | Файл |
|---|---|
| `PropertyInspectorPaneBrushKey` → `Surface` (был `SurfaceAlt`) + комментарий, чем WF этот ключ красит | `AiRpaStudio\Helpers\WfDesignerTheme.cs` (`:279`) |
| Новый проход `ApplyCategoryHairlines` (hairline 1 px `Separator` в `Grid #ExpandedHeader`, `Name = HairlineName`), константы `CategoryHeaderName`/`HairlineName`, вызов в `SetPropertyStyles` | `AiRpaStudio\Helpers\PropertyWindowStyleHelper.cs` |
| Комментарий у `expander.Background = surface`: на нём держится плита строк | там же (`ApplyValueEditors`) |
| Стражи: `Pane == Surface`; `PropertyHelper_CategoryHeaderGetsHairline`, `PropertyHelper_CategoryHairline_IsIdempotentAndFollowsTheme`, `PropertyHelper_CategoryHairline_DoesNotChangeTreeSignature` (+ `BuildCategoryHeaderTree`) | `AiRpaStudio.Tests\WfDesignerThemeTests.cs`, `AiRpaStudio.Tests\WfThemeTests.cs` |
| Живой пробник панели: рендер + подсчёт пикселей по цветам палитры, hairline категорий, `-DumpTree` (какой ключ WF что рисует) | `tools\designer-ui-diagnostics\Inspect-PropertyPanel.ps1` (+ строка в `README.md`) |
| Документация правила | `AiRpaStudio\AGENTS.md` (раздел WF-контролов) |

Отклонения от плана (по итогам живой проверки):

1. **Этап 2.3 — вариант (A)**: разделители строк свойств не рисуются. После перевода `Pane` на `Surface`
   панель однотонная; швы 1 px были той же подложкой, что и полосы, и их исчезновение — ожидаемое
   следствие. Вариант (B) не делался.
2. **Этап 2.2 (полоса имени типа) — правка не понадобилась**: снизу полосу уже отделяет `Border`
   панели инструментов (`PropertyInspectorBorderBrushKey` = `Separator`), на рендере линия на месте.
3. **Этап 4.3**: пробник сделан не в `probe\DesignerThemeProbe.cs`, а отдельным скриптом
   `Inspect-PropertyPanel.ps1` (тот же каталог `tools\designer-ui-diagnostics`): пробник на C# собирается
   через `csc` и не имеет доступа к `internal`-типам, а скрипт грузит собранную студию и вызывает
   `WfDesignerTheme`/`PropertyWindowStyleHelper` по рефлексии. Тесты `PropertyHelper_TypeLabelBandStaysOnSurface`
   и `PropertyHelper_HairlineDoesNotChangeSignature` из плана заменены одним — `…CategoryHairline_DoesNotChangeTreeSignature`
   (полоса имени типа проверяется на уровне ключа, в `WfDesignerThemeTests`).

Проверка (после правки):

* `tools\designer-ui-diagnostics\Inspect-PropertyPanel.ps1`: `Surface` 170 676 px, **`SurfaceAlt` 0 px**,
  `Separator` 1794 px, у заголовка категории ровно одна линия `StudioHairline`; то же для
  `-ActivityKind Sequence` (2422 px `Separator`, 1 линия) и в режиме `-DumpTree`.
* Юнит-стражи: `vstest` по `WfThemeTests` + `WfDesignerThemeTests` — 92/92 passed.
* Полный прогон `AiRpaStudio.Tests`: новых падений нет (набор падений — подмножество `baseline_testrun.txt`;
  обрыв прогона на `StackOverflowException` есть и в базовой линии).
* Тематические наборы (`StudioPaletteTests`, `ThemeAcceptanceTests`, `WfActivityThemeTests`,
  `WfDesignerSurfaceTests`, `WfDesignerTableThemeTests`, `LogPanelThemeTests`, `ToolboxThemeTests` и др.) —
  162/165, три падения прежние (нет `dev-docs\Vs2026_Theme_Plan.md`).

