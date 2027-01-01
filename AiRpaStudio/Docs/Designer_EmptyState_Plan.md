# План: заглушка пустого дизайнера («клеточка» по макет2.jpg)

Статус: **реализовано** (вариант Б: полотно в клеточку + плита-подсказка; стражи —
`AiRpaStudio.Tests\DesignerEmptyStateTests.cs`, `StudioPaletteTests.EmptyDesignerTokens_FollowTheMockup`,
`ThemeAcceptanceTests.ThemedXaml`).
Место: `AiRpaStudio\Docs\Designer_EmptyState_Plan.md` — dev-документ проекта (в справку студии не входит,
зарегистрирован в `AiRpaStudio.Tests\DocsLocaleGuardTests.AllowedRootDocs`; в сборке — элемент `<None>`,
в выходную папку не копируется).
Область: `AvalonDock.Themes.Metro\Theme.xaml` (плита панели документов),
`AiRpaStudio\Helpers\StudioPalette.cs` + `StudioBrushes.cs`, новый `AiRpaStudio\Resources\DesignerEmptyState.xaml`,
`AiRpaStudio\App.xaml`, `AiRpaStudio\ViewModels\MainViewModel.cs`, `Resources\Main.resx` / `Main.ru-RU.resx`,
стражи в `AiRpaStudio.Tests`.

Задача: когда в панели документов нет ни одной вкладки (файл не открыт) **или вообще не загружен проект**,
вместо пустой плиты показывать заглушку. Внешний вид — как на `макет2.jpg`: тёмное полотно **в клеточку**.

---

## 1. Замеры макета (что именно рисовать)

Масштаб снимка `макет2.jpg` (2720×1530) — **×1.25** от логических DIP. Проверено по трём известным
размерам из `MainView.xaml`: полоса заголовка `Height="32"` → 40 px, строка меню `MinHeight="26"` → 33 px,
тулбар (`LogLevelButtonStyle` 28 + паддинги) → 44 px. Дальше все цифры уже в DIP.

| Что | Значение в макете | В DIP |
|---|---|---|
| Плита панели документов (рамка 1 px) | x 507…1780, y 129…992 | 1018 × 690 |
| Полотно внутри плиты | `#141418` (замер 19,20,24) | ≈ `Dock.Backdrop` `#141519` |
| Шаг сетки | 56.7 px по вертикали (13 интервалов), 57.2 px по горизонтали (12 интервалов) | **45.6** (см. §4.1) |
| Толщина линии | 1 px | 1 DIP |
| Цвет линии | пик 37–40 на фоне 19–20 (JPEG-размытие 1.25 px линии) | ≈ `#26272E` |
| Начало сетки | первая линия ровно через **одну клетку** от внутреннего угла плиты (x 565 при кромке 509; y 188 при кромке 131) | тайл привязан к левому верхнему углу плиты |
| Полоса вкладок | отсутствует (`Model.ShowHeader == false`) | заглушка занимает всю плиту |
| Текст/иконка в центре | **отсутствуют** — только полотно в клеточку | см. §6 (решение дизайнера) |

Проверено по сборке WF: `System.Activities.Presentation.dll` не содержит ни `TileMode`, ни `DrawingBrush`,
ни `GridLine` — «клеточка» это **не** сетка дизайнера WF, её надо рисовать самим (сейчас в репозитории
тайловых кистей нет вообще: `git grep TileMode` пуст).

---

## 2. Диагноз по исходникам (что сейчас на этом месте)

| Что | Где | Чем красится сейчас |
|---|---|---|
| Плита панели документов при 0 вкладок | `AvalonDock.Themes.Metro\Theme.xaml:958` `AvalonDock_ThemeMetro_DocumentPaneControlStyle`, `Background = {DynamicResource AvalonDock_Surface}` → `Border x:Name="ContentPanel"` (`:1018`) | `AvalonDock_Surface` = `Surface` `#1B1C21` — **светлее** полотна макета (`#141519`) |
| Содержимое панели | там же: `ContentPresenter x:Name="PART_SelectedContentHost"` (`:1031`) | при `ChildrenCount == 0` пуст — рисуется только плита |
| Шапка панели | триггер `Model.ShowHeader == False` (`:1069`) → `CornerRadius 3`, шапка схлопнута | уже как в макете |
| Кто знает про «нет вкладок» | модель AvalonDock: `Model.ChildrenCount` (по этому же свойству уже работает триггер скрытия шеврона меню, `:1063`) | готовый, реактивный источник правды |
| Кто знает про «нет проекта» | `Models\Main.cs` → `ProjectManager.ProjectFolder` (string, `BaseModel` с `OnPropertyChanged`) | в `MainViewModel` не проброшено |

Вывод: нужен **свой слой в шаблоне панели документов** (внутри `ContentPanel`, под `PART_SelectedContentHost`),
включаемый по `Model.ChildrenCount == 0`, а разметку и кисти даёт студия.

---

## 3. Архитектурное решение (и почему так)

1. **Заглушка живёт в шаблоне панели документов, а не в `MainView.xaml`.** Оверлей поверх `DockingManager`
   (`MainView.xaml:726`, `Grid.Row="3"`) пришлось бы верстать по пикселям панели, он перекрыл бы её рамку
   1 px, скругление 3 DIP и разъезжался бы при ресайзе/сплите/отрыве вкладки. В шаблоне панели заглушка
   автоматически получает рамку, скругление и обрезку по контуру (`RoundedClip.Radius="3"`, `ClipToBounds`).
2. **Контент отдаёт студия, тема — только хост.** `AvalonDock.Themes.Metro` не ссылается на `RPA` (обратной
   зависимости нет и быть не должно), поэтому в шаблоне:
   `ContentControl x:Name="EmptyStateHost"` с `ContentTemplate="{DynamicResource Studio.EmptyDesigner.Template}"`.
   Приём уже принят в проекте: тема точно так же читает `{DynamicResource Studio.FontFamily}` (`:26`), который
   пишет студия. Ключ-шаблон студия кладёт в `Application.Resources` (файл-словарь из `App.xaml`).
3. **Фиктивную вкладку-документ не создаём.** Она попала бы в сессию (`ProjectSessionStore`), в «Сохранить всё»,
   в Ctrl+Tab и в меню вкладок — заглушка не документ.
4. **Кисти — кодом.** Правило студии (`AiRpaStudio\AGENTS.md`): `Studio.*` в XAML не объявляются (иначе
   `ResourceReferenceExpression` → `XamlParseException` на сеттерах стилей); тайловую кисть строит
   `StudioBrushes` и пересобирает при смене темы (`AppSettings.ApplyTheme` → `StudioBrushes.ApplyToApplication`).

---

## 4. Этапы работ

### Этап 1. Палитра и кисти

**1.1. `AiRpaStudio\Helpers\StudioPalette.cs`** (по образцу токенов док-панелей, `:88` / `:181` / `:204`):

- Новые константы-токены:
  - `EmptyDesignerCanvasToken = "EmptyDesignerCanvas"`, значение dark `#141519`, light `#EDEDED`;
  - `EmptyDesignerGridLineToken = "EmptyDesignerGridLine"`, значение dark `#26272E`, light `#DCDDE0`.
- Обе в `TokenNames` (`:88`), иначе `StudioPaletteTests.BothThemes_DefineEveryToken` их не увидит.
  - `EmptyDesignerCanvas` → в `NeutralTokenNames` (`:130`): dark (20,21,25) chroma 5 ≤ 6 ✓;
  - `EmptyDesignerGridLine` → в `TextTokenNames` (`:144`): dark (38,39,46) chroma 8 ≤ 12 ✓
    (в `NeutralTokenNames` нельзя — тест требует chroma ≤ 6).
- Геометрия сетки (не токен цвета, а константа, как `PanelCornerRadius`, `:160`):
  - `EmptyDesignerGridCell = 46d` (макет даёт 45.6; 46 — ровное, расхождение 0.9 %; если нужна
    пиксельная сверка — поставить 45.6d, кисть от значения не зависит);
  - `EmptyDesignerGridThickness = 1d`;
  - комментарий со ссылкой на §1 этого плана (замеры макета) — как это сделано у остальных токенов.

**1.2. `AiRpaStudio\Helpers\StudioBrushes.cs`**:

- Ключи: `EmptyDesignerGridKey = "Studio.EmptyDesigner.Grid"` (тайловая кисть),
  `EmptyDesignerCanvasKey = "Studio.EmptyDesigner.Background"` (сплошная, страховка для тестов и для
  «плиты» подсказки, §5).
- **Новый список** `PatternKeys = { EmptyDesignerGridKey }`. В `AliasKeys` (`:98`) класть нельзя:
  `StudioBrushesTests.Apply_FillsEveryAliasWithFrozenSolidBrush` требует от каждого алиаса `SolidColorBrush`.
- `ApplyPalette` (`:198`) → новый `SetPatternBrushes(target, palette)`:

```csharp
double cell = StudioPalette.EmptyDesignerGridCell;

var lines = new GeometryGroup();
lines.Children.Add(new LineGeometry(new Point(0, 0), new Point(cell, 0)));   // верхняя кромка клетки
lines.Children.Add(new LineGeometry(new Point(0, 0), new Point(0, cell)));   // левая кромка клетки
lines.Freeze();

var pen = new Pen(Brush(palette.EmptyDesignerGridLine), StudioPalette.EmptyDesignerGridThickness);
pen.Freeze();

var drawing = new DrawingGroup();
drawing.Children.Add(new GeometryDrawing(Brush(palette.EmptyDesignerCanvas), null,
    new RectangleGeometry(new Rect(0, 0, cell, cell))));
drawing.Children.Add(new GeometryDrawing(null, pen, lines));
drawing.Freeze();

var brush = new DrawingBrush(drawing)
{
    TileMode = TileMode.Tile,
    Viewport = new Rect(0, 0, cell, cell),
    ViewportUnits = BrushMappingMode.Absolute,
    Stretch = Stretch.None,
    AlignmentX = AlignmentX.Left,
    AlignmentY = AlignmentY.Top
};
brush.Freeze();   // Freezable → кладём в словарь как готовый объект (как и остальные кисти)
```

  Линии идут по кромкам (0 и cell) → **первая видимая линия на расстоянии ровной клетки** от угла, как в
  макете; линия в (0,0) совпадает с рамкой панели 1 DIP. Если на приёмке она читается как «рамка стала
  толще» — сдвинуть `Viewport` на `(1, 1)` (шаг сохраняется, первая линия уйдёт на 1 DIP внутрь).
- Кисть не завязана на DPI-масштаб (`ViewportUnits=Absolute`), поэтому на 125 %/150 % шаг остаётся
  одинаковым в DIP; толщину 1 DIP **не** переводить в `Aliased` — в макете линия тоже мягкая.

### Этап 2. Разметка заглушки (студия)

**2.1.** Новый файл `AiRpaStudio\Resources\DesignerEmptyState.xaml` — `ResourceDictionary`:

- `DataTemplate x:Key="Studio.EmptyDesigner.Template"`:
  - корень: `Grid Background="{DynamicResource Studio.EmptyDesigner.Grid}"` (+ `SnapsToDevicePixels="True"`);
    сетка занимает всю плиту панели (фон = тайловая кисть, слой-подложка не нужен);
  - **слой 2 — подсказка по центру** (§6, вариант Б; при варианте А слой просто не делаем):
    `Border` `Background="{DynamicResource Studio.Surface}"`, `BorderBrush="{DynamicResource Studio.Separator}"`,
    `BorderThickness="1"`, `CornerRadius="4"`, `Padding="24,20"`, `MaxWidth="420"`,
    `HorizontalAlignment="Center"`, `VerticalAlignment="Center"`;
    содержимое — `StackPanel`:
    1. `materialIcons:MaterialIcon Kind="SitemapOutline" Width="44" Height="44"`
       `Foreground="{DynamicResource Studio.ForegroundMuted}"`;
    2. `TextBlock` заголовок: `FontSize="15"`, `Foreground="{DynamicResource Studio.Foreground}"`,
       `HorizontalAlignment="Center"`, `Margin="0,10,0,0"`;
    3. `TextBlock` подсказка: `FontSize="12"`, `TextWrapping="Wrap"`, `TextAlignment="Center"`,
       `Foreground="{DynamicResource Studio.ForegroundMuted}"`, `Margin="0,6,0,0"`;
    4. `StackPanel Orientation="Horizontal"` с двумя кнопками (`Margin="0,16,0,0"`).
  - Два состояния по `{Binding IsProjectLoaded}` (`DataTrigger`, `Value="False"` / `Value="True"`):
    переключают `Text`/`Visibility` блоков подсказки и `CommandParameter` кнопок:

    | Состояние | Заголовок | Подсказка | Кнопки (`Command="{Binding Cmd}"`) |
    |---|---|---|---|
    | проект не загружен | `lang_designer_empty_no_project_title` | `lang_designer_empty_no_project_hint` | «Открыть проект» → `CmdTryLoadProject`; «Новый проект» → `CmdVsNewProjectFromTemplate` |
    | проект загружен, файл не открыт | `lang_designer_empty_no_document_title` | `lang_designer_empty_no_document_hint` | «Создать активность» → `CmdAddNewActivityToProject`; «Открыть XAML» → `CmdWorkflowOpen` |

    Команды уже есть и именно так вызываются из тулбара/меню (`MainView.xaml:478-524`).
  - Стиль кнопок — собственный ключ в этом же словаре (`EmptyStateButtonStyle`), без MaterialDesign:
    плита кнопки = `Studio.Surface` (как у панели — читается на полотне `Dock.Backdrop`),
    `BorderBrush = Studio.Separator`, `BorderThickness = 1`, `CornerRadius = 3`,
    `Foreground = Studio.Foreground`, `Padding = 12,6`, `FontFamily = {DynamicResource Studio.FontFamily}`;
    триггеры: `IsMouseOver` → `Studio.Hover`, `IsPressed` → `Studio.Selected`, `IsEnabled=False` → `Opacity 0.4`,
    `FocusVisualStyle = {x:Null}`. Кисть — только `{DynamicResource Studio.*}`, ни одного `#RRGGBB`
    (иначе `ThemeAcceptanceTests.ThemedXaml_HaveNoHardcodedColors`).

**2.2.** `AiRpaStudio\App.xaml` (`:10-27`): добавить в `MergedDictionaries`
`<ResourceDictionary Source="Resources/DesignerEmptyState.xaml" />` (рядом со `Themes/StudioScrollBar.xaml`).
Файл добавить в список `ThemeAcceptanceTests.ThemedXaml` (`AiRpaStudio.Tests\ThemeAcceptanceTests.cs:26-52`) —
csproj SDK-style, отдельных `Page`-записей не требуется.

**2.3.** `AiRpaStudio\ViewModels\MainViewModel.cs`: свойство состояния
`public bool IsProjectLoaded => !string.IsNullOrWhiteSpace(main?.ProjectManager?.ProjectFolder);`
+ в `InitializeViewModel()` подписка на `main.ProjectManager.PropertyChanged` →
`if (e.PropertyName == nameof(ProjectManager.ProjectFolder)) OnPropertyChanged(nameof(IsProjectLoaded));`
(отписка при пересоздании модели — как это уже сделано для `CustomWfDesigner.PropertyChanged` в `Models\Main.cs:57`).
Альтернатива без VM: `DataTrigger` на `ProjectFolder` через конвертер — но тогда не переиспользовать
существующий `BoolToVisibility`; выбран вариант со свойством.

**2.4.** Локализация (`AiRpaStudio\Resources\Main.resx` + `Main.ru-RU.resx`, ключи `lang_*`,
в XAML — `{DynamicResource lang_*}`):

| Ключ | RU | EN |
|---|---|---|
| `lang_designer_empty_no_project_title` | Проект не открыт | No project open |
| `lang_designer_empty_no_project_hint` | Откройте проект или создайте новый — здесь появится дизайнер процесса. | Open a project or create a new one — the process designer will appear here. |
| `lang_designer_empty_no_document_title` | Файл не открыт | No file open |
| `lang_designer_empty_no_document_hint` | Выберите файл в панели «Проекты» или создайте активность. | Select a file in the Projects panel or create an activity. |

### Этап 3. Хост заглушки в шаблоне панели документов

`AvalonDock.Themes.Metro\Theme.xaml`, `AvalonDock_ThemeMetro_DocumentPaneControlStyle` (`:958`):

1. `Border x:Name="ContentPanel"` (`:1018`) — внутрь `Grid`:

```xml
<Border x:Name="ContentPanel" Grid.Row="1" Grid.Column="0" Padding="0" CornerRadius="0,0,3,3"
        Background="{TemplateBinding Background}" ...>
    <Grid>
        <!-- Заглушка пустой панели документов: контент и шаблон даёт студия
             (Studio.EmptyDesigner.Template). Слой ниже ContentPresenter: пока документы есть,
             хост свёрнут (Collapsed) и мышь не перехватывает. -->
        <ContentControl x:Name="EmptyStateHost"
                        Focusable="False"
                        Content="{Binding DataContext, RelativeSource={RelativeSource AncestorType={x:Type avalonDock:DockingManager}}}"
                        ContentTemplate="{DynamicResource Studio.EmptyDesigner.Template}"
                        Visibility="Collapsed" />
        <ContentPresenter x:Name="PART_SelectedContentHost" Margin="0" ContentSource="SelectedContent" ... />
    </Grid>
</Border>
```

2. Новый триггер в `ControlTemplate.Triggers` (по образцу скрытия шеврона, `:1063`):

```xml
<DataTrigger Binding="{Binding RelativeSource={RelativeSource Mode=Self}, Path=Model.ChildrenCount}" Value="0">
    <Setter TargetName="EmptyStateHost" Property="Visibility" Value="Visible" />
</DataTrigger>
```

3. Проверить/сохранить: `PART_SelectedContentHost` остаётся на месте с тем же именем (AvalonDock ищет его по
   имени, см. `DocumentPaneSelectionWiringTests`); `Border Grid.RowSpan="2" Background="Transparent"` (ловец
   мыши) в шаблоне идёт **первым** и остаётся ниже — кнопки заглушки кликабельны; триггеры `ShowHeader=False`,
   `SelectedContent.IsActive`, `IsHostedInFloatingWindow` (`:1069-1091`) не конфликтуют (при 0 документов шапки нет,
   плита скруглена со всех сторон, тайл обрезается по `RoundedClip.Radius="3"`).
4. `AvalonDock_Surface` и фон WF-дизайнера **не меняем**: полотно `#141519` — это только полотно заглушки.
   Когда документ открыт, плита и поверхность дизайнера остаются как сейчас.
5. Заглушка автоматически работает и в отцепленной (floating) панели документов; пустых плавающих окон
   AvalonDock не держит, так что отдельного условия не требуется.

### Этап 4. Поведение и обновление

- Источник правды — `LayoutDocumentPane.ChildrenCount` (модель AvalonDock): вкладки дизайнеров, редакторы
  кода/XAML и вкладка панели NuGet считаются одинаково, ручных подписок не нужно.
- Проверить сценарии (этап 5 — тестами, приёмка — глазами):

| Сценарий | Ожидание |
|---|---|
| старт студии, проект не загружен | полотно в клеточку + подсказка «Проект не открыт» |
| открыт проект, ни один файл не открыт | полотно + подсказка «Файл не открыт» |
| открыт `Main.xaml` в дизайнере | заглушки нет |
| открыт только редактор кода/XAML | заглушки нет |
| открыта панель NuGet (вкладка документа) | заглушки нет |
| закрыт последний файл | заглушка возвращается |
| закрыт проект (`CmdCloseProject`) | подсказка переключается на «Проект не открыт» |
| смена темы dark ↔ light | полотно и линии меняются на палитровые, текст читается |

### Этап 5. Стражи (TDD: тесты пишутся первыми, red → green)

Новый файл `AiRpaStudio.Tests\DesignerEmptyStateTests.cs`:

1. `DocumentPaneTemplate_HostsStudioEmptyState` — в `Theme.xaml` в
   `AvalonDock_ThemeMetro_DocumentPaneControlStyle` есть `EmptyStateHost` с
   `ContentTemplate="{DynamicResource Studio.EmptyDesigner.Template}"` и `ContentPresenter x:Name="PART_SelectedContentHost"`,
   а также `DataTrigger` по `Model.ChildrenCount == 0` → `Visible`.
2. `EmptyStateTemplate_IsRegisteredInAppResources` — `Resources\DesignerEmptyState.xaml` подключён в `App.xaml`,
   содержит `DataTemplate x:Key="Studio.EmptyDesigner.Template"`, использует `Studio.EmptyDesigner.Grid` и
   `Studio.EmptyDesigner.Background`, и **не** содержит зашитых цветов (файл добавлен в `ThemedXaml`).
3. `StudioBrushes_FillEmptyDesignerGridWithFrozenTileBrush` — `StudioBrushes.Apply(new ResourceDictionary())` кладёт
   `DrawingBrush` с `TileMode == TileMode.Tile`, `ViewportUnits == Absolute`, `Viewport == (0,0,cell,cell)`,
   `IsFrozen == true`; `Studio.EmptyDesigner.Background` — замороженный `SolidColorBrush`.
4. `EmptyDesignerGridBrush_IsRebuiltOnThemeSwitch` — `ApplyPalette` для dark/light даёт разные цвета полотна и
   линии (`DockBackdrop`-уровень тёмной темы / светлой), и повторный вызов заменяет кисть (не «залипает»).
5. `EmptyDesignerGridBrush_PaintsLinesWithCellStep` — рендер `Rectangle` с этой кистью в `RenderTargetBitmap`
   (образец — `ValidationIconGlyphTests`/`Inspect-PropertyPanel.ps1`): на строке пикселей ловится периодичность
   линий, шаг = `StudioPalette.EmptyDesignerGridCell` ±1, первая линия — на расстоянии одной клетки от края.
6. `EmptyStateButtons_UseStudioCommands` — в шаблоне есть `Command="{Binding Cmd}"` с параметрами
   `CmdTryLoadProject` / `CmdVsNewProjectFromTemplate` / `CmdAddNewActivityToProject` / `CmdWorkflowOpen`
   (страж против «мёртвых» кнопок) и ни одного `MessageBox`.
7. `MainViewModel_IsProjectLoaded_TracksProjectFolder` — `IsProjectLoaded == false` при пустом `ProjectFolder`,
   `true` после установки, и `PropertyChanged(nameof(IsProjectLoaded))` приходит при смене поля.
8. `EmptyStateLocalizationKeys_ExistInBothLanguages` — все четыре ключа `lang_designer_empty_*` есть в
   `Main.resx` и `Main.ru-RU.resx` (образец — тест локализации главного меню).
9. **Живой** страж (по образцу `ThemeXamlTests.DocumentTabStyle_RendersPaletteBrushes` / `NuGetPanelLayoutTests`):
   поднять `DockingManager` с `MetroTheme`, панель документов без детей → `EmptyStateHost.Visibility == Visible`
   и её шаблон отрисован; добавить `LayoutDocument` → `Collapsed`; удалить → снова `Visible`.
   Здесь же проверка, что `Content` хоста = `MainViewModel` (`DockManager.DataContext`).

Расширить существующие:

- `AiRpaStudio.Tests\StudioPaletteTests.cs` — новый тест `EmptyDesignerTokens_FollowTheMockup`
  (значения dark: canvas `#141519`, линия `#26272E`, светлая тема — светлее/темнее соответственно;
  по образцу `DockPanelTokens_FollowTheMockup`, `:98`).
- `AiRpaStudio.Tests\ThemeAcceptanceTests.cs` — `Resources\DesignerEmptyState.xaml` в `ThemedXaml`.
- Прогнать без изменений: `ThemeXamlTests` (в т.ч. `ThemeXaml_EveryDynamicResourceKeyIsWrittenByStudio` — ключ
  `Studio.*` под фильтр `AvalonDock_*` не попадает), `ThemeAcceptanceTests.App_MergesOnlyOneStudioThemeDictionary`,
  `App_HasNoDynamicResourceLookupsInResourceValues` (в самом `App.xaml` по-прежнему одна строка `<ResourceDictionary
  Source=...>`), `DocumentPaneSelectionWiringTests`, `StartupPerformanceGuardTests` (кисть статическая, строится
  один раз вместе с палитрой — на старт не влияет).

### Этап 6. Приёмка

1. Снимок экрана студии без проекта → `tools\designer-ui-diagnostics\Get-UiSnapshot.ps1 -ImagePath ...`:
   - полотно панели документов `#141519`, пик линий 37–40, шаг 45.6–46 DIP (±1 px на 125 %);
   - гистограмма без «чужих» цветов (MaterialDesign-акцент, системные кисти).
2. То же после открытия проекта (без файла) и после закрытия последнего файла.
3. Переключение темы → светлая: полотно/линия из светлой палитры, текст подсказки читается.
4. Проверка «не мешает»: клики по вкладкам, сплит документов, отрыв вкладки в плавающее окно, Ctrl+Tab.

---

## 5. Что НЕ входит в объём

- Фон поверхности WF-дизайнера (`designerViewGrid`/`DesignerViewBackground`) — остаётся `Surface`.
- Сетка под открытыми документами (в макете её видно только в пустой панели).
- Правка `AvalonDock_Surface` / фона плиты панели документов.
- Производительность WF-дизайнера, `LayoutDocumentPane` и сессии вкладок.

---

## 6. Решение, которое надо подтвердить у дизайнера

Макет показывает в пустой панели **только полотно в клеточку** — без текста, иконки и кнопок (§1).
При этом задача сформулирована как «красивая заглушка» — то есть, возможно, нужна подсказка.

- **Вариант А (ровно как макет):** только полотно в клеточку. Тогда из этапа 2 убираются слой 2, стиль кнопок,
  локализация (2.4) и `IsProjectLoaded` (2.3); из этапа 5 — тесты 6, 7, 8.
- **Вариант Б (рекомендую, заложен в план по умолчанию):** полотно в клеточку + деликатная плита-подсказка по
  центру (иконка `Studio.ForegroundMuted`, заголовок, одна строка пояснения, две кнопки действий). Плита
  перекрывает линии под текстом, поэтому клеточка не мешает читаемости; акцента нет — только яркость, как
  требует палитра.

Вариант переключается в один шаг (удалить/добавить слой 2 и связанные тесты), поэтому реализацию можно
начинать с варианта Б и по замечанию дизайнера откатиться к А.
