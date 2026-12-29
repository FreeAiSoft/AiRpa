# План: фон панели «Лог» по макету (макет2.jpg)

Статус: **выполнено** (этапы 1–5 + стражи; см. §5 «Что сделано»).
Область: панель «Log» — `LogControlLibrary\Controls\LogViewerControl.xaml(.cs)`,
`LogControlLibrary\Converters\MessageColumnWidthConverter.cs`, стражи в `AiRpaStudio.Tests`.

Жалоба приёмки (снимок `Снимок11.PNG`): «местами фон не тот» — в районе скролла, выпадающий
список ComboBox, поле поиска, фон (плита) списка внизу под последней строкой.

---

## 1. Диагноз по исходникам (что именно даёт «не тот» фон)

Палитра тёмной темы (`AiRpaStudio\Helpers\StudioPalette.cs:174-184`):
`Surface #1B1C21`, `SurfaceAlt #2E2E2F`, `Hover #333638`, `Selected #404046`,
`Separator #373737`, `SeparatorStrong #48484F`, `Foreground #F1F1F1`, `ForegroundMuted #9DA0A6`.
Ключи пишет `StudioBrushes.ApplyToApplication()` в ресурсы приложения.

Что не так в четырёх зонах:

| Зона снимка | Причина в коде |
|---|---|
| Полоса **справа**, рядом со скроллом | Арифметика колонок. `MessageColumnWidthConverter.cs`: `LevelColumnWidth = 80`, `ScrollbarMargin = 20`; в XAML колонка «Уровень» — `Width="60"` (`LogViewerControl.xaml:463`), а плоский скролл студии — 10 px (`Themes\StudioScrollBar.xaml`, `Width/MinWidth/MaxWidth = 10`). Итог: сумма колонок `100 + 60 + (W − 200) = W − 40` → справа от колонки «Сообщение» остаётся **зазор 40 px**, в котором видна подложка `ListView` + жёлоб скролла. |
| **Низ** списка (под последней строкой) | У `ListView` (`LogViewerControl.xaml:430`) не задан `Background` и нет своего шаблона. Плиту рисует то, что окажется под ним (AvalonDock-плита / системный шаблон), а не `Studio.Surface`. Плюс шаблон Aero2/MaterialDesign добавляет свои прямоугольники в углах `ScrollViewer`. |
| **Строки сообщений** (цвет «плывёт») | Строки не имеют своей плиты: `LogEntryItemStyle` (`:160-188`) кладёт полупрозрачную накладку уровня (alpha `0x18`), а Trace — вообще `Transparent`. Композиция идёт поверх неизвестной подложки из п.2, поэтому оттенок строк не совпадает с макетом. |
| **Выпадающий список** ComboBox (`:408-416`) | У ComboBox нет шаблона — работает неявный стиль MaterialDesign (App.xaml подключает `MaterialDesign2.Defaults.xaml`). Popup, карточка списка, hover/selection пунктов и шеврон рисуются кистями `MaterialDesign.Brush.*` (это не палитра студии) плюс тень popup. Локальные `Foreground`/`Background` шаблон игнорирует частично. |
| **Поле поиска** (`:421-424`) | Заданы только `Foreground`/`Background`/`CaretBrush`, шаблон — снова MaterialDesign: своя подчёркивающая линия, свои `hover/focus`-рамки из `MaterialDesign.Brush.TextBox.*`, свои паддинги/высота. |
| Ячейки строк (`:451`, `:470`, `:518`) | Каждая ячейка — `TextBox` с неявным стилем MaterialDesign (`:470` — вообще `BasedOn="{StaticResource {x:Type TextBox}}"`): подчёркивание, паддинги, min-height внутри каждой строки. Для read-only ячейки это лишний chrome и лишний вес в виртуализованном списке. |
| Прочее в popup настроек (`:348`, `:356`) | Числовой `TextBox` и `CheckBox` «Автопрокрутка» — без стилей, то есть целиком на MaterialDesign. |

Вывод: чинить надо не «кисти», а **отсутствие собственных шаблонов/плит** у трёх контролов
(`ListView`, `ComboBox`, `TextBox`) + арифметику ширины колонки сообщений. Палитры и токенов
достаточно, новых ключей `Studio.*` не требуется.

---

## 2. Этапы работ

### Этап 1. Плита панели и списка (лечит «низ» и жёлоб скролла)

`LogControlLibrary\Controls\LogViewerControl.xaml`:
1. Корневой `<Grid>` (`:220`) → `Background="{DynamicResource Studio.Surface}"` — панель всегда
   сама красит свою плиту (как требуют диалоги/панели студии).
2. Новый `Style x:Key="LogListViewStyle" TargetType="ListView"`: `Background = Studio.Surface`,
   `BorderThickness = 0`, `Foreground = Studio.Foreground`, `FocusVisualStyle = {x:Null}`,
   `ScrollViewer.HorizontalScrollBarVisibility = Disabled`,
   `Template` = `Border(Background=TemplateBinding Background, CornerRadius=0)` →
   `ScrollViewer(Focusable=False, CanContentScroll=False, Horizontal=Disabled, Vertical=Auto)` →
   `ItemsPresenter` + `GridViewHeaderRowPresenter` (шапка внутри того же Border).
   В шаблоне нет ни одной кисти MaterialDesign → акцент и системные плашки не пробиваются.
3. `ListView` (`:430`) → `Style="{StaticResource LogListViewStyle}"`; локальные
   `BorderThickness="0"`/`Foreground` убрать (они в стиле).
4. Следствие: накладки уровней (`0x18`) и Trace-строки композируются поверх ровно
   `Studio.Surface`, как в макете; жёлоб скролла (прозрачный `Grid` в `StudioScrollBar.xaml`)
   показывает ту же плиту.

### Этап 2. Арифметика колонок (лечит полосу справа)

`LogControlLibrary\Converters\MessageColumnWidthConverter.cs`:
1. `LevelColumnWidth`: `80` → `60`; `ScrollbarMargin`: `20` → `10`
   (ширина `StudioScrollBarStyle`), в комментариях — ссылка на источник значений.
2. Лучше вместо констант — `MultiBinding` с `ActualWidth` трёх колонок и `ActualWidth` `ListView`
   (тогда рассинхрон невозможен), константы оставить как fallback. Решение за исполнителем,
   этап 2.1 ниже обязателен в любом случае.
3. Страж-тест (см. §3) фиксирует, что значения конвертера совпадают с `Width` колонок в XAML и
   шириной скролла студии — именно это расхождение и породило зазор.

### Этап 3. ComboBox по макету (лечит выпадающий список)

В ресурсы `LogViewerControl.xaml` добавить (образец — `RPA.NuGet\Views\NuGetPanel.Styles.xaml`
`NuGet.ComboBoxStyle` / `NuGet.ComboBoxItemStyle` / `NuGet.StretchedToggleButtonStyle`, строки 311-470):
1. `LogComboBoxItemStyle` (`ComboBoxItem`): `Padding 6,4`, `Foreground = Studio.Foreground`,
   шаблон = `Border` + `ContentPresenter`; триггеры: `IsMouseOver` → `Studio.Hover`,
   `IsSelected` → `Studio.Selected`.
2. `LogStretchedToggleButtonStyle` (`ToggleButton`) — **обязательно явным `Style`** у внутреннего
   переключателя шаблона: в `MaterialDesign2.Defaults.xaml` есть неявный стиль `ToggleButton`
   с жёстким `Width = 34` (правило зафиксировано в `AiRpaStudio\AGENTS.md`); без явного стиля
   коробка комбобокса становится 34 px.
3. `LogComboBoxStyle` (`ComboBox`): `Background = Studio.Surface`, `BorderBrush = Studio.Separator`,
   `BorderThickness = 1`, `Foreground = Studio.Foreground`, `ItemContainerStyle = LogComboBoxItemStyle`,
   `FocusVisualStyle = {x:Null}`; шаблон: `Grid` → `ToggleButton` (внутри — `Border` с рамкой и
   подписью `ContentPresenter`, `TextTrimming=CharacterEllipsis`) + `MaterialIcon Kind="ChevronDown"`
   цвета `Studio.ForegroundMuted`; `Popup` (`AllowsTransparency=True`, без тени) → `Border`
   `Background = Studio.Surface`, `BorderBrush = Studio.Separator`, `BorderThickness = 1`,
   `MinWidth = ActualWidth`, `MaxHeight = MaxDropDownHeight` → `ScrollViewer` → `ItemsPresenter`.
   Триггеры: `IsMouseOver` → рамка `Studio.SeparatorStrong`, `IsDropDownOpen` → `Studio.Selected`,
   `IsEnabled=False` → `Opacity 0.4`.
4. На `ComboBox` (`:408`) — `Style="{StaticResource LogComboBoxStyle}"`, локальные
   `Foreground`/`Background`/`FontFamily` убрать.
5. Проверить, что popup-список рисует плоский скролл студии (10 px) и что `MaxDropDownHeight`
   (`320`) сохраняется.

### Этап 4. Поле поиска и поле в popup настроек

1. `LogSearchTextBoxStyle` (`TextBox`): `Background = Studio.Surface`,
   `Foreground = Studio.Foreground`, `CaretBrush = Studio.Foreground`,
   `SelectionBrush = Studio.Selected`, `BorderBrush = Studio.Separator`, `BorderThickness = 1`,
   `Padding 4,0`, `VerticalContentAlignment = Center`, `FocusVisualStyle = {x:Null}`,
   шаблон = `Border` → `ScrollViewer x:Name="PART_ContentHost"`; триггер
   `IsKeyboardFocused` → рамка `Studio.SeparatorStrong`. Геометрия — как у
   `NuGet.OverlayTextBoxStyle` (24-26 px высоты, без подчёркивания MaterialDesign).
2. Применить: поле поиска (`:421`) и `TextBox` «Макс. записей» в popup (`:348`).
3. `LogCheckBoxStyle` (`CheckBox`) для «Автопрокрутка» (`:356`) — 14×14 рамка `Studio.SeparatorStrong`
   + галочка `Studio.Foreground` (образец — `NuGet.CheckBoxStyle`), `Foreground = Studio.Foreground`.
   Заодно перестанет тянуться акцент MaterialDesign.
4. Мелочь по тулбару: иконкам кнопок (`DeleteOutline`, `Export`, `Refresh`, `ContentCopy`, `Cog`,
   `CheckAll`, `CheckboxBlankOutline`, `:283-325`) задать явный
   `Foreground="{DynamicResource Studio.ForegroundMuted}"` (сейчас цвет приходит из системной
   кисти `ControlText`), чтобы не зависеть от системных кистей.

### Этап 5. Ячейки строк: убрать TextBox-chrome

1. Заменить три ячейки (`:451` время, `:470` уровень с DataTrigger-цветами, `:518` сообщение) с
   `TextBox` на `TextBlock` (`IsReadOnly`/`Background="Transparent"`/`BorderThickness="0"`/
   `IsTabStop="False"` больше не нужны): в шаблоне больше нет ни подчёркивания, ни паддингов
   MaterialDesign, ни лишнего контрола на каждую строку виртуализованного списка.
   DataTrigger-раскраска уровня сохраняется один-в-один (переносится в `TextBlock.Style`).
2. **Решение по приёмке:** если в панели принято выделять и копировать часть текста сообщения
   мышью — вместо `TextBlock` нужен chrome-less `TextBox`-стиль (`LogCellTextBoxStyle` с шаблоном
   из одного `ScrollViewer x:Name="PART_ContentHost"`). Тогда текст остаётся выделяемым, а
   артефакты MaterialDesign всё равно уходят. По умолчанию в плане — `TextBlock`.

### Этап 6. Мелочи, обнаруженные по пути (не «фон», но рядом)

1. `MessageColumnWidthConverter` и минимальная ширина 200 — при узкой панели появляется
   горизонтальный скролл; при `HorizontalScrollBarVisibility=Disabled` (этап 1) он не появится,
   но текст сообщения начнёт обрезаться справа — проверить на ширине панели 300 px.
2. `ScrollViewer.CanContentScroll="False"` (`:436`) при `VirtualizingPanel.IsVirtualizing="True"`:
   контейнерная виртуализация в этом режиме не работает (только пиксельная). Это вопрос
   производительности на больших логах, **в объём этой задачи не входит** — зафиксировать
   отдельной задачей, чтобы правка дизайна не смешалась с перф-правкой.
3. `AvalonDock`-панель лога создаётся кодом (`MainView.xaml.cs:879-888`) без своего `Background` —
   после этапа 1 это не важно (панель красит себя сама), менять не нужно.

---

## 3. Стражи (TDD: тесты пишутся первыми, red → green)

Новый файл `AiRpaStudio.Tests\LogPanelThemeTests.cs` (в `AiRpaStudio\AGENTS.md` уже есть ссылки на
`LogAndChatThemeTests.*`, которых в репозитории нет — либо создать их под этим именем, либо
обновить ссылки в AGENTS.md; решить при реализации):

1. `LogViewer_HasOwnSurfacePlate` — в XAML есть `Background="{DynamicResource Studio.Surface}"`
   у корневого `Grid` и в стиле `ListView`.
2. `LogViewer_ListViewHasOwnTemplateAndNoHorizontalScroll` — `ListView` использует
   `LogListViewStyle`, в шаблоне нет `MaterialDesign`-кистей, `HorizontalScrollBarVisibility=Disabled`.
3. `LogViewer_ToolbarInputsUseExplicitStyles` — у `ComboBox`/`TextBox` тулбара задан `Style`
   (локальных `Background`/`Foreground` недостаточно: шаблон MaterialDesign их игнорирует).
4. `LogViewer_TemplateToggleButtonsHaveExplicitStyle` — внутренние `ToggleButton` в наших шаблонах
   имеют явный `Style` (иначе неявный MDI-стиль с `Width = 34`).
5. `MessageColumnWidth_MatchesColumnsAndScrollBar` — значения конвертера равны `Width` колонок
   в XAML (100 и 60) и ширине `StudioScrollBarStyle` (10); сумма колонок == `ListView.ActualWidth`
   (этот страж и ловит полосу 40 px).
6. `LogViewer_RowsHaveNoTextBoxChrome` (или `..._CellsUseChromeLessHost`) — в ячейках нет
   `TextBox` с неявным стилем MaterialDesign.
7. Прогон «в живую» без App.xaml (как в `NuGetPanelLayoutTests`): хостим `LogViewerControl`
   в окне с палитрой, применяем `StudioBrushes.ApplyToApplication`, проверяем фактические кисти:
   `ListView.Background == Studio.Surface`, фон popup-`Border` == `Studio.Surface`,
   фон поля поиска == `Studio.Surface`, hover/selected пунктов == `Studio.Hover`/`Studio.Selected`.
8. Существующие стражи продолжают работать: `ThemeAcceptanceTests.ThemedXaml_HaveNoHardcodedColors`
   (файл уже в списке `ThemedXaml` — новых hex-цветов быть не должно),
   `..._HaveNoNamedColorAttributes`, `LogPopup_HasNoDropShadow`, `ThemedXaml`-проверки шрифтов
   (`StudioFontTests`).

## 4. Проверка результата (приёмка)

1. Сборка: `MSBuild AiRpa.sln /p:Configuration=Release` → 0 ошибок.
2. Тесты: `MSBuild AiRpaStudio.Tests\AiRpaStudio.Tests.csproj -t:Build`, затем
   `vstest.console.exe AiRpaStudio.Tests\bin\Debug\net48\AiRpaStudio.Tests.dll`.
3. Визуально, в тёмной и светлой темах: панель «Лог» — плита `Surface`, полосы справа от
   колонки «Сообщение» нет (колонка доходит до скролла), под последней строкой — та же плита,
   popup ComboBox — `Surface` с hairline-рамкой, поле поиска — `Surface` с hairline.
4. Точечная сверка с `макет2.jpg` через `tools\designer-ui-diagnostics\Get-UiSnapshot.ps1`
   (снимок + выборка пикселей плиты/шапки/строк) — числами, а не «на глаз».

## 5. Что сделано (реализация)

1. `LogControlLibrary\Controls\LogViewerControl.xaml`:
   * корневая `Grid` → `Background="{DynamicResource Studio.Surface}"`;
   * новые стили в ресурсах панели (только ключи `Studio.*`, ни одной кисти MaterialDesign):
     `LogListViewStyle` (плита + шаблон: `GridViewHeaderRowPresenter` вне `ScrollViewer`'а +
     `ScrollViewer PART_ScrollViewer` с `Studio.Surface`, `HorizontalScrollBarVisibility=Disabled`),
     `LogComboBoxStyle` + `LogComboBoxItemStyle` + `LogStretchedToggleButtonStyle`,
     `LogInputTextBoxStyle` (поиск и «Макс. записей»), `LogCheckBoxStyle` («Автопрокрутка»),
     `LogCellTextBoxStyle` (ячейки строк — chrome-less `TextBox`, текст по-прежнему выделяется
     и копируется), неявный `GridViewColumnHeader` `BasedOn CustomGridViewColumnHeaderStyle`
     (его получает служебный padding-заголовок презентера);
   * `ListView`, `ComboBox`, оба `TextBox`, `CheckBox` и три ячейки используют эти стили;
   * фон свёрнутой коробки фильтра и поля поиска — та же плита `Studio.Surface` + hairline
     (правка по замечанию приёмки: `SurfaceAlt`-плашка не меняла вид полей и читалась светлым
     пятном; в макет2 заливки у полей нет, зону даёт рамка 1 px);
   * иконки кнопок тулбара красятся `Studio.ForegroundMuted` (было — наследование системной кисти).
2. `LogControlLibrary\Converters\MessageColumnWidthConverter.cs`: `LevelColumnWidth` 80 → 60,
   `ScrollbarMargin` 20 → 10 (ширина плоского скролла студии) — колонки снова доходят до скролла.
3. `AiRpaStudio.Tests\LogPanelThemeTests.cs` — 12 стражей: исходники XAML/конвертера, живая
   раскладка (кисти плиты, шапки, строк, поля поиска и popup) и пиксели кадра
   `RenderTargetBitmap` (шапка, область под последней строкой, правый край списка = `Studio.Surface`).
4. Проверено: `MSBuild AiRpa.sln /p:Configuration=Release` — без ошибок; `vstest` по
   `LogPanelThemeTests` — 12/12; тематические наборы (`ThemeAcceptanceTests`, `StudioFontTests`,
   `StudioBrushesTests`, `StudioScrollBarTests`, `StudioPaletteTests`, `ThemeXamlTests`,
   `StudioThemeTests`) — 106 из 110, 4 падения существовали до правки и к панели логов не относятся
   (отсутствуют `dev-docs\Vs2026_Theme_Plan.md` и `RPA.Chat\Themes\ChatFonts.cs`).

## 6. Заливка иконки Fatal (макет2.jpg)

`StudioBrushes.SetSemanticBrushes`: `Studio.Semantic.Log.Fatal` был вторым красным `#A63A3A`
(рядом с `Error #D14B4B` — на глаз не отличался). В макет2 глиф-череп в строке фильтров панели
фиолетовый: попиксельный замер ядра глифа (x 727..745, y 1050..1075) даёт среднее `#A74ABC`.
Значение заменено на `#A74ABC`; буквы уровня Fatal в строках (`LogLevelToColorConverter`) не
трогались — в макет2 строк с уровнем Fatal нет, поэтому решения по ним макет не задаёт.
Стражи: `LogPanelThemeTests.FatalFilterIcon_IsMockupPurple`, `..._FatalIconInPanel_IsFilledWithSemanticBrush`.

## 7. Инверсия кнопок фильтров по уровням

Замечание приёмки: кнопки фильтров (Trace…Fatal) выглядели светлее во включённом состоянии
(`Studio.Selected` при `IsChecked=True`) и темнее в выключенном (`Transparent` → плита панели).
Сделано ровно наоборот, `LogLevelToggleButtonStyle` в `LogControlLibrary\Controls\LogViewerControl.xaml`:

| Состояние | Фон | Рамка |
|---|---|---|
| выключен (фильтр не активен) | `Studio.SurfaceAlt` #2E2E2F | `Studio.Separator` #373737 |
| включён (`IsChecked=True`) | `Studio.Surface` #1B1C21 («вдавлен» в плиту панели) | `Studio.SeparatorStrong` #48484F |
| наведение на выключенный | `Studio.Hover` #333638 | — |
| наведение на включённый | `Studio.SurfaceAlt` (MultiTrigger) | — |

Порядок яркости: включённый (Surface) < выключенный (SurfaceAlt) < hover выключенного (Hover).
`Studio.Selected` из стиля убран. Рамка включённого ярче — иначе кнопка сливается с плитой панели.
Побочный полезный эффект: в обычном состоянии (все фильтры включены) тулбар выглядит плоским,
как в макет2, где плашек под кнопками нет вовсе; плашка появляется только у выключенного фильтра.
Кнопки команд (`LogLevelButtonStyle`: очистить/экспорт/сброс/копировать/настройки и «выбрать
все/снять») не менялись.

Стражи: `LogPanelThemeTests.Xaml_LevelFilterButtonsAreDarkerWhenChecked` (по исходнику, комментарии
вырезаны), `..._Hosted_LevelFilterButtonsAreDarkerWhenChecked` (живые кисти всех шести кнопок в
обоих состояниях) и `..._Rendered_LevelFilterButtonFillFollowsState` (пиксели кадра).

## 8. Риски и открытые вопросы

1. **Ключевое решение (этап 5):** оставляем ли выделение текста сообщения мышью
   (`TextBlock` vs chrome-less `TextBox`). От этого зависит объём этапа.
2. Шаблоны `ListView`/`ComboBox`/`TextBox` пишем в ресурсах `LogViewerControl.xaml` (панель
   самодостаточна, как сейчас) или выносим в общий словарь студии, чтобы переиспользовать в
   других панелях. В рамках этой задачи — локально, в `LogControlLibrary`.
3. Порядок разбора словаря: `BasedOn`/`StaticResource` внутри `UserControl.Resources`
   разрешаются по порядку объявления — базовые стили объявлять выше наследников
   (грабли `NuGetPanelThemeTests.StylesXaml_ResolvesStaticResourcesInDeclarationOrder`).
4. `LogControlLibrary` не ссылается на `RPA.Helpers` — только строковые ключи `Studio.*`,
   никаких `StudioBrushes`-констант и тем более hex-цветов в XAML.
5. В светлой теме накладки уровней (alpha `0x18` в конвертерах) специально не меняются — их
   проверяем глазами, а не подгоняем под тёмный макет.
