# Единый стиль окон студии (по дизайну док-панелей AvalonDock)

**Статус:** план + дизайн-код. Рабочий код ещё не изменён.
**Область:** `AiRpaStudio\Views\*` (11 окон), общий каркас — новый переиспользуемый слой.
**Порядок работ:** сначала этап 0 (каркас) → **приёмка одного (пилотного) окна** → только после приёмки остальные окна.

---

## 1. Что не так сейчас

Каждое окно в `AiRpaStudio\Views` собирает «каркас» окна руками. В 11 файлах повторяется один и тот же
блок из ~20 строк: `WindowChrome` → `Border` 1 px → `Grid` с `RowDefinition Height="32"` →
`<controls:StudioTitleBar>` → `Grid Margin="12"`. Копии уже разошлись:

| Расхождение | Где видно |
|---|---|
| Шрифт заголовка окна — Roboto **12** (наследуется от окна), а у панели AvalonDock — **14** (`TitleTextBlockStyle`) | `Controls\StudioTitleBar.xaml` (у `TitleText` нет `FontSize`) |
| Полоса заголовка диалога — `Studio.TitleBarBackground` (`#202020`, полоса шапки главного окна), а не полоса заголовка панели `Dock.PanelHeader` (`#272A33`); нет hairline под полосой | `StudioTitleBar.xaml` |
| Кнопки диалогов — неявный стиль MaterialDesign (свои отступы, тень, капс, ripple); в заглушке панели документов — своя плита (`CornerRadius=3`, hairline, `Padding 12,6`, `FontSize 12`) | `Views\*.xaml` vs `Resources\DesignerEmptyState.xaml` (`Studio.EmptyDesigner.ButtonStyle`) |
| Размеры кнопок задаются в каждом окне вручную (`Height="32" MinWidth="120" Margin="0,0,8,0"`) | 7 окон, 16 кнопок |
| Поля ввода: `StartScriptView` — `SurfaceAlt` + `SeparatorStrong` + `Padding 6`, `ProjectCreatorView` — сырой MaterialDesign `TextBox`, `ErrorView` — свой `Padding 8` | `Views\*.xaml` |
| Заголовок в теле окна: `FontSize="15" FontWeight="SemiBold"` (`ErrorView`, `ProjectCompatibilityView`), в других окнах заголовка в теле нет вовсе | `ErrorView.xaml:70`, `ProjectCompatibilityView.xaml:83` |

Итог: единого «дизайн-кода окна» нет, поэтому окна выглядят по-разному и каждая правка стиля = 11 правок.

---

## 2. Эталон: что именно копируем

Дизайн-код окон = дизайн док-панели AvalonDock. Никаких новых цветов и чисел не выдумываем.

| Элемент окна | Значение | Откуда взято |
|---|---|---|
| Плита окна | `Studio.Surface` + hairline 1 px `Studio.Separator` | правило 6 темизации: «каждая докпанель обведена рамкой 1 px» |
| Скругление окна | `8` (`StudioPalette.WindowCornerRadius`) — DWM на Win11, region-fallback на Win10 | `Helpers\WindowCorner.cs` |
| Обрезка содержимого по скруглению | `avalonDockThemes:RoundedClip.Radius="8"` | `AvalonDock\Themes\RoundedClip.cs` (то же, что у плиты панели) |
| Полоса заголовка | высота `32`, фон `Studio.PanelHeader` = `StudioThemeColors.DockPanelHeader` (`#272A33` / `#F7F7F7`), hairline снизу `Studio.Separator` | `AvalonDock.Themes.Metro\Theme.xaml:335` (`AnchorablePaneTitle`, `BorderThickness="0,0,0,1"`) |
| Шрифт заголовка | Roboto, **14**, Normal, цвет `Studio.Foreground` | `AvalonDock.Themes.Metro\Theme.xaml:23` (`TitleTextBlockStyle`) |
| Кнопки полосы заголовка | 46×32, `MaterialIcon` 16×16, hover `Studio.Hover`, закрытие — `Studio.CloseHover*` | `Controls\StudioTitleBar.xaml` (не меняем) |
| Тело окна | `Surface`, внешний отступ `12` | как во всех диалогах сейчас |
| Кнопка | плита `Surface`, hairline `Separator` 1 px, `CornerRadius=3`, Roboto 12, `Padding 12,6`, hover `Hover`, pressed `Selected`, disabled `Opacity 0.4` | `Resources\DesignerEmptyState.xaml` (`Studio.EmptyDesigner.ButtonStyle`) — **эталон кнопок** |
| Подпись/подсказка | `Studio.ForegroundMuted`, 12, `TextWrapping=Wrap` | заглушка панели документов |
| Заголовок в теле окна | Roboto **14** `SemiBold` (было 15 — приводим к размеру заголовка панели) | `TitleTextBlockStyle` + текущий `ErrorView` |
| Поле ввода | плита `SurfaceAlt`, hairline `SeparatorStrong`, `CornerRadius=3`, `Padding 8,6`, `MinHeight 32` | `StartScriptView.xaml` + заглушка |
| Подвал (кнопки) | вправо, `Margin 0,12,0,0` | как во всех диалогах сейчас |

Правила, которые дизайн-код обязан соблюдать (иначе падают существующие стражи):

* цвета — только `{DynamicResource Studio.*}`; зашитых `#RRGGBB` и named-цветов нет
  (`ThemeAcceptanceTests.ThemedXaml_HaveNoHardcodedColors`);
* кисти `Studio.*` пишет **код** (`Helpers\StudioBrushes.cs`), в XAML алиасы не объявляются
  (`<DynamicResource x:Key=... ResourceKey=.../>` запрещён — `StudioBrushesTests`);
* `WindowChrome` **нельзя** держать в `Style`: это `Freezable`, привязанный к окну, поэтому chrome
  задаёт базовый класс (как раньше — разметка каждого окна);
* новые стили — **только с `x:Key`** (никаких неявных стилей): иначе поменяется вид тулбаров
  главного окна и MaterialDesign-контролов;
* шрифт — только `{DynamicResource Studio.FontFamily}` (`StudioFontTests`).

---

## 3. Дизайн-код (переиспользуемый слой)

Три новых объекта и три точечные правки — дальше любое окно становится «только содержимым».

### 3.1. `AiRpaStudio\Themes\StudioDialogShell.xaml` — НОВЫЙ файл

Единственное место, где описан вид окна и кнопок студии.

```xml
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    xmlns:controls="clr-namespace:RPA.Controls"
                    xmlns:avalonDockThemes="clr-namespace:AvalonDock.Themes;assembly=AvalonDock">

    <!--
        Единый каркас окон студии. Эталон — док-панель AvalonDock (AvalonDock.Themes.Metro\Theme.xaml):
        плита Surface + hairline, полоса заголовка Dock.PanelHeader с hairline снизу, шрифт заголовка
        Roboto 14 (TitleTextBlockStyle), кнопки — как в заглушке панели документов
        (Resources\DesignerEmptyState.xaml, «Создать активность» / «Открыть xaml»).

        Правила: цвета — только {DynamicResource Studio.*} (зашитых #RRGGBB быть не должно,
        страж ThemeAcceptanceTests.ThemedXaml_HaveNoHardcodedColors); кисти пишет код (StudioBrushes),
        алиасы в XAML не объявляются. Все стили здесь ИМЕЮТ x:Key — неявных стилей быть не должно,
        иначе меняется вид тулбаров главного окна и контролов MaterialDesign.
    -->

    <!--  Кнопка студии. 1:1 с прежним Studio.EmptyDesigner.ButtonStyle:
          плита Surface, hairline Studio.Separator, радиус 3 (как у панели), Roboto 12, Padding 12,6.  -->
    <Style x:Key="Studio.ButtonStyle"
           TargetType="{x:Type Button}">
        <Setter Property="Background"
                Value="{DynamicResource Studio.Surface}" />
        <Setter Property="BorderBrush"
                Value="{DynamicResource Studio.Separator}" />
        <Setter Property="BorderThickness"
                Value="1" />
        <Setter Property="Foreground"
                Value="{DynamicResource Studio.Foreground}" />
        <Setter Property="FontFamily"
                Value="{DynamicResource Studio.FontFamily}" />
        <Setter Property="FontSize"
                Value="12" />
        <Setter Property="Padding"
                Value="12,6" />
        <Setter Property="Margin"
                Value="0,0,8,0" />
        <Setter Property="SnapsToDevicePixels"
                Value="True" />
        <Setter Property="FocusVisualStyle"
                Value="{x:Null}" />
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="{x:Type Button}">
                    <Border x:Name="ButtonPlate"
                            Background="{TemplateBinding Background}"
                            BorderBrush="{TemplateBinding BorderBrush}"
                            BorderThickness="{TemplateBinding BorderThickness}"
                            CornerRadius="3"
                            SnapsToDevicePixels="True">
                        <ContentPresenter Margin="{TemplateBinding Padding}"
                                          HorizontalAlignment="Center"
                                          VerticalAlignment="Center"
                                          RecognizesAccessKey="True" />
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver"
                                 Value="True">
                            <Setter TargetName="ButtonPlate"
                                    Property="Background"
                                    Value="{DynamicResource Studio.Hover}" />
                        </Trigger>
                        <Trigger Property="IsPressed"
                                 Value="True">
                            <Setter TargetName="ButtonPlate"
                                    Property="Background"
                                    Value="{DynamicResource Studio.Selected}" />
                        </Trigger>
                        <Trigger Property="IsEnabled"
                                 Value="False">
                            <Setter Property="Opacity"
                                    Value="0.4" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!--
        Кнопка подвала диалога: та же плита, что Studio.ButtonStyle, но с выровненной минимальной
        шириной — так ряд «Сохранить / Не сохранять / Отмена» не разной длины.
        Если приёмка первого окна покажет, что нужна полная идентичность заглушке — строки окна
        используют Studio.ButtonStyle без этого стиля (разница только в MinWidth/Height).
    -->
    <Style x:Key="Studio.DialogButtonStyle"
           TargetType="{x:Type Button}"
           BasedOn="{StaticResource Studio.ButtonStyle}">
        <Setter Property="MinWidth"
                Value="120" />
        <Setter Property="Height"
                Value="32" />
    </Style>

    <!--  Подвал диалога: кнопки вправо, отступ сверху 12.  -->
    <Style x:Key="Studio.Dialog.FooterStyle"
           TargetType="{x:Type StackPanel}">
        <Setter Property="Orientation"
                Value="Horizontal" />
        <Setter Property="HorizontalAlignment"
                Value="Right" />
        <Setter Property="Margin"
                Value="0,12,0,0" />
    </Style>

    <!--  Подпись-подсказка (мелкий серый текст): как в заглушке панели документов.  -->
    <Style x:Key="Studio.Dialog.HintStyle"
           TargetType="{x:Type TextBlock}">
        <Setter Property="Foreground"
                Value="{DynamicResource Studio.ForegroundMuted}" />
        <Setter Property="FontFamily"
                Value="{DynamicResource Studio.FontFamily}" />
        <Setter Property="FontSize"
                Value="12" />
        <Setter Property="TextWrapping"
                Value="Wrap" />
    </Style>

    <!--  Заголовок в теле диалога (иконка + название): размер как у заголовка док-панели — 14.  -->
    <Style x:Key="Studio.Dialog.HeaderTextStyle"
           TargetType="{x:Type TextBlock}">
        <Setter Property="Foreground"
                Value="{DynamicResource Studio.Foreground}" />
        <Setter Property="FontFamily"
                Value="{DynamicResource Studio.FontFamily}" />
        <Setter Property="FontSize"
                Value="14" />
        <Setter Property="FontWeight"
                Value="SemiBold" />
        <Setter Property="VerticalAlignment"
                Value="Center" />
    </Style>

    <!--  Поле ввода: плита SurfaceAlt + hairline SeparatorStrong, радиус 3 (как у панели).  -->
    <Style x:Key="Studio.Dialog.TextBoxStyle"
           TargetType="{x:Type TextBox}">
        <Setter Property="Background"
                Value="{DynamicResource Studio.SurfaceAlt}" />
        <Setter Property="Foreground"
                Value="{DynamicResource Studio.Foreground}" />
        <Setter Property="BorderBrush"
                Value="{DynamicResource Studio.SeparatorStrong}" />
        <Setter Property="BorderThickness"
                Value="1" />
        <Setter Property="FontFamily"
                Value="{DynamicResource Studio.FontFamily}" />
        <Setter Property="Padding"
                Value="8,6" />
        <Setter Property="MinHeight"
                Value="32" />
        <Setter Property="VerticalContentAlignment"
                Value="Center" />
        <Setter Property="HorizontalScrollBarVisibility"
                Value="Disabled" />
        <Setter Property="SnapsToDevicePixels"
                Value="True" />
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="{x:Type TextBox}">
                    <Border x:Name="TextBoxPlate"
                            Background="{TemplateBinding Background}"
                            BorderBrush="{TemplateBinding BorderBrush}"
                            BorderThickness="{TemplateBinding BorderThickness}"
                            CornerRadius="3"
                            SnapsToDevicePixels="True">
                        <ScrollViewer x:Name="PART_ContentHost"
                                      Margin="{TemplateBinding Padding}"
                                      VerticalAlignment="{TemplateBinding VerticalContentAlignment}"
                                      Focusable="False"
                                      VerticalScrollBarVisibility="Auto" />
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property="IsKeyboardFocused"
                                 Value="True">
                            <Setter TargetName="TextBoxPlate"
                                    Property="BorderBrush"
                                    Value="{DynamicResource Studio.ForegroundMuted}" />
                        </Trigger>
                        <Trigger Property="IsEnabled"
                                 Value="False">
                            <Setter Property="Opacity"
                                    Value="0.4" />
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!--
        Каркас окна-диалога студии: плита + полоса заголовка панели + тело с отступом 12.
        Разметка окна содержит только содержимое — ни WindowChrome, ни Border, ни StudioTitleBar,
        ни Background/Foreground/FontFamily в ней больше нет (это всё здесь и в StudioDialogWindow).
    -->
    <Style x:Key="Studio.DialogWindowStyle"
           TargetType="{x:Type controls:StudioDialogWindow}">
        <Setter Property="Background"
                Value="{DynamicResource Studio.Surface}" />
        <Setter Property="Foreground"
                Value="{DynamicResource Studio.Foreground}" />
        <Setter Property="FontFamily"
                Value="{DynamicResource Studio.FontFamily}" />
        <Setter Property="UseLayoutRounding"
                Value="True" />
        <Setter Property="SnapsToDevicePixels"
                Value="True" />
        <Setter Property="Template">
            <Setter.Value>
                <ControlTemplate TargetType="{x:Type controls:StudioDialogWindow}">
                    <!--  Плита: Surface + hairline 1 px, скругление окна (StudioPalette.WindowCornerRadius = 8);
                          RoundedClip обрезает содержимое по скруглению — как у плиты док-панели.  -->
                    <Border x:Name="WindowPlate"
                            Background="{TemplateBinding Background}"
                            BorderBrush="{DynamicResource Studio.Separator}"
                            BorderThickness="1"
                            CornerRadius="8"
                            avalonDockThemes:RoundedClip.Radius="8"
                            SnapsToDevicePixels="True">
                        <DockPanel LastChildFill="True">
                            <!--  Полоса заголовка как у док-панели: своя полоса Dock.PanelHeader и hairline под ней.  -->
                            <controls:StudioTitleBar DockPanel.Dock="Top"
                                                     HeaderBackground="{DynamicResource Studio.PanelHeader}"
                                                     ShowMinimize="{Binding ShowMinimize, RelativeSource={RelativeSource TemplatedParent}}"
                                                     ShowClose="{Binding ShowClose, RelativeSource={RelativeSource TemplatedParent}}" />
                            <ContentPresenter Margin="12" />
                        </DockPanel>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

</ResourceDictionary>
```

### 3.2. `AiRpaStudio\Controls\StudioDialogWindow.cs` — НОВЫЙ файл

Базовый класс окна: `chrome`, скругление, стиль-каркас. Никакой разметки — только то, что нельзя
выразить в стиле.

```csharp
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using RPA.Helpers;

namespace RPA.Controls
{
    /// <summary>
    /// Базовое окно студии (диалог): каркас — скруглённая плита и полоса заголовка как у док-панели
    /// AvalonDock. Вид каркаса задаёт стиль <c>Studio.DialogWindowStyle</c> из
    /// <c>Themes\StudioDialogShell.xaml</c>, поэтому в разметке окна остаётся только содержимое:
    /// ни <c>WindowChrome</c>, ни рамки, ни <c>StudioTitleBar</c>, ни <c>Background</c>/<c>Foreground</c>.
    /// <para>
    /// <c>WindowChrome</c> ставится кодом, а не стилем: это <see cref="Freezable"/>, привязанный к
    /// конкретному окну, — общий экземпляр из <c>Style</c> использовать нельзя.
    /// </para>
    /// </summary>
    public class StudioDialogWindow : Window
    {
        /// <summary>Ключ стиля-каркаса в <c>Themes\StudioDialogShell.xaml</c>.</summary>
        public const string ShellStyleKey = "Studio.DialogWindowStyle";

        /// <summary>Толщина кромки изменения размера — как у диалогов до перевода на каркас.</summary>
        private const double ResizeBorder = 6d;

        /// <summary>Кнопка «свернуть» в полосе заголовка. У диалогов скрыта: они не в панели задач.</summary>
        public static readonly DependencyProperty ShowMinimizeProperty =
            DependencyProperty.Register(
                nameof(ShowMinimize),
                typeof(bool),
                typeof(StudioDialogWindow),
                new PropertyMetadata(false));

        /// <summary>Кнопка «закрыть» в полосе заголовка.</summary>
        public static readonly DependencyProperty ShowCloseProperty =
            DependencyProperty.Register(
                nameof(ShowClose),
                typeof(bool),
                typeof(StudioDialogWindow),
                new PropertyMetadata(true));

        public StudioDialogWindow()
        {
            // Каркас приходит стилем: разметка окна — только содержимое.
            SetResourceReference(StyleProperty, ShellStyleKey);
            ApplyChrome(ResizeBorder);
        }

        /// <summary>Показывать кнопку «свернуть» (по умолчанию — нет).</summary>
        public bool ShowMinimize
        {
            get => (bool)GetValue(ShowMinimizeProperty);
            set => SetValue(ShowMinimizeProperty, value);
        }

        /// <summary>Показывать кнопку «закрыть» (по умолчанию — да).</summary>
        public bool ShowClose
        {
            get => (bool)GetValue(ShowCloseProperty);
            set => SetValue(ShowCloseProperty, value);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            // ResizeMode задаётся разметкой уже после конструктора: у окна фиксированного размера
            // кромку ресайза убираем, иначе WindowChrome раздаёт NC-хит-тест «за изменение размера».
            if (ResizeMode == ResizeMode.NoResize)
            {
                ApplyChrome(0d);
            }

            // Скругление: DWM на Windows 11, region-fallback по CornerRadius — на Windows 10.
            // Вызывается здесь, а не в каждом окне: HWND доступен только после SourceInitialized.
            _ = WindowCorner.Enable(this);
        }

        /// <summary>
        /// Ставит окну собственный <see cref="WindowChrome"/>: системной полосы заголовка нет
        /// (<c>CaptionHeight = 0</c>), стеклянной рамки нет, радиус — из палитры
        /// (<see cref="StudioPalette.WindowCornerRadius"/> = 8, нужно и для DWM, и для region-fallback).
        /// </summary>
        private void ApplyChrome(double resizeBorder)
        {
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0d,
                GlassFrameThickness = new Thickness(0d),
                CornerRadius = new CornerRadius(StudioPalette.WindowCornerRadius),
                ResizeBorderThickness = new Thickness(resizeBorder),
                UseAeroCaptionButtons = false
            });
        }
    }
}
```

### 3.3. Правки `AiRpaStudio\Controls\StudioTitleBar.xaml` / `.xaml.cs` (3 штуки)

Полоса заголовка диалога становится **полосой заголовка панели**: свой фон, hairline снизу, шрифт 14.

**XAML** — обернуть существующий `Grid` в `Border` и добавить стиль заголовка:

```xml
    <UserControl.Resources>
        <!--  Шрифт заголовка — как у заголовка док-панели AvalonDock
              (AvalonDock.Themes.Metro\Theme.xaml:23, TitleTextBlockStyle: Roboto 14).  -->
        <Style x:Key="StudioTitleBarTitleStyle"
               TargetType="{x:Type TextBlock}">
            <Setter Property="FontFamily"
                    Value="{DynamicResource Studio.FontFamily}" />
            <Setter Property="FontSize"
                    Value="14" />
            <Setter Property="SnapsToDevicePixels"
                    Value="True" />
        </Style>
        <!--  ... остальные ресурсы как были ...  -->
    </UserControl.Resources>

    <!--  Полоса заголовка: фон — DP HeaderBackground (по умолчанию Studio.TitleBarBackground,
          каркас диалога подставляет Studio.PanelHeader); снизу hairline — как у AnchorablePaneTitle
          (BorderThickness="0,0,0,1").  -->
    <Border x:Name="HeaderStrip"
            Background="{Binding HeaderBackground, ElementName=Root}"
            BorderBrush="{DynamicResource Studio.Separator}"
            BorderThickness="0,0,0,1">
        <Grid Background="Transparent"
              MouseLeftButtonDown="TitleBar_MouseLeftButtonDown">
            <!--  ... колонки и кнопки как были ...  -->
            <TextBlock x:Name="TitleText"
                       Style="{StaticResource StudioTitleBarTitleStyle}"
                       Margin="10,0,0,0"
                       VerticalAlignment="Center"
                       TextTrimming="CharacterEllipsis"
                       Foreground="{DynamicResource Studio.TitleBarForeground}"
                       Text="{Binding Title, RelativeSource={RelativeSource AncestorType={x:Type Window}}}" />
            <!--  ...  -->
        </Grid>
    </Border>
```

**Code-behind** — новый DP `HeaderBackground` с умолчанием из палитры:

```csharp
using System.Windows.Media;   // Brush
using RPA.Helpers;            // StudioBrushes

        /// <summary>
        /// Фон полосы заголовка. По умолчанию — <c>Studio.TitleBarBackground</c> (как у главного окна);
        /// каркас диалога (<c>Themes\StudioDialogShell.xaml</c>) подставляет <c>Studio.PanelHeader</c> —
        /// полосу заголовка док-панели AvalonDock.
        /// </summary>
        public static readonly DependencyProperty HeaderBackgroundProperty =
            DependencyProperty.Register(
                nameof(HeaderBackground),
                typeof(Brush),
                typeof(StudioTitleBar),
                new PropertyMetadata(null));

        public StudioTitleBar()
        {
            InitializeComponent();

            // Умолчание — ссылкой на ресурс, а не значением: ключ пишет StudioBrushes (и в оффлайн-пути
            // окна ошибки его подкладывает ErrorDialog.EnsurePalette), поэтому смена темы подхватывается.
            SetResourceReference(HeaderBackgroundProperty, StudioBrushes.TitleBarBackgroundKey);
        }

        /// <summary>Фон полосы заголовка (по умолчанию — Studio.TitleBarBackground).</summary>
        public Brush HeaderBackground
        {
            get => (Brush)GetValue(HeaderBackgroundProperty);
            set => SetValue(HeaderBackgroundProperty, value);
        }
```

> Замечание для стражей: `StudioTitleBarTests.TitleBar_UsesPaletteOnly` ищет строку
> `Studio.TitleBarBackground` в `StudioTitleBar.xaml`. Ключ переехал в `SetResourceReference(...)`
> конструктора — страж надо перевести на code-behind (см. §5).

### 3.4. Правка `AiRpaStudio\Helpers\StudioBrushes.cs` — ключ `Studio.PanelHeader`

```csharp
        /// <summary>Полоса заголовка панели (дизайн док-панели AvalonDock, токен Dock.PanelHeader).</summary>
        public const string PanelHeaderKey = "Studio.PanelHeader";
```

* добавить `PanelHeaderKey` в `AliasKeys` (иначе `StudioBrushesTests` его не проверит);
* в `SetAliases`: `Set(target, PanelHeaderKey, palette.DockPanelHeader);`

Ключ нейтральный (без акцента), дублирует значение `DockingThemeBrushes.PanelHeaderKey`
(`AvalonDock_PanelHeader`) — так же, как `Studio.ToolbarBackground` дублирует полосу шапки.

### 3.5. Правка `AiRpaStudio\App.xaml` — подключить словарь

```xml
                <ResourceDictionary Source="Themes/StudioTheme.xaml" />
                <!--  Каркас и кнопки всех окон студии: плита и полоса заголовка как у док-панели AvalonDock.  -->
                <ResourceDictionary Source="Themes/StudioDialogShell.xaml" />
                <!-- Плоские скроллы 10px: подключается последним, иначе неявный стиль MaterialDesign побеждает. -->
                <ResourceDictionary Source="Themes/StudioScrollBar.xaml" />
                <ResourceDictionary Source="Resources/DesignerEmptyState.xaml" />
```

### 3.6. Правка `AiRpaStudio\Resources\DesignerEmptyState.xaml` — кнопки на общий стиль

Заглушка панели документов остаётся **эталоном**, но её стиль кнопок становится алиасом общего
(ключ сохраняем — на него смотрит `DesignerEmptyStateTests`):

```xml
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    xmlns:materialIcons="clr-namespace:Material.Icons.WPF;assembly=Material.Icons.WPF">

    <ResourceDictionary.MergedDictionaries>
        <ResourceDictionary Source="/AiRpaStudio;component/Themes/StudioDialogShell.xaml" />
    </ResourceDictionary.MergedDictionaries>

    <!--  Ключ сохранён стражем DesignerEmptyStateTests: это алиас на общий стиль кнопок студии
          (Themes\StudioDialogShell.xaml, Studio.ButtonStyle). Своей копии сеттеров здесь больше нет.  -->
    <Style x:Key="Studio.EmptyDesigner.ButtonStyle"
           TargetType="{x:Type Button}"
           BasedOn="{StaticResource Studio.ButtonStyle}" />

    <!--  ... DataTemplate Studio.EmptyDesigner.Template без изменений ...  -->
</ResourceDictionary>
```

### 3.7. Как выглядит окно после перевода (пример — пилот `UnsavedChangesView`)

Было 105 строк: `WindowChrome` + `Border` + `Grid` с `RowDefinition Height="32"` + `StudioTitleBar`
+ 3 кнопки с ручными `Height/MinWidth/Margin`.

```xml
<controls:StudioDialogWindow x:Class="RPA.Views.UnsavedChangesView"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
        xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
        xmlns:materialIcons="clr-namespace:Material.Icons.WPF;assembly=Material.Icons.WPF"
        xmlns:controls="clr-namespace:RPA.Controls"
        mc:Ignorable="d"
        Height="200"
        Width="467"
        MinHeight="183"
        MinWidth="400"
        Title="{DynamicResource lang_unsaved_title}"
        WindowStartupLocation="CenterOwner"
        ResizeMode="NoResize"
        ShowInTaskbar="False">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto" />
            <RowDefinition Height="Auto" />
        </Grid.RowDefinitions>

        <Grid>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="Auto" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>

            <materialIcons:MaterialIcon Kind="AlertCircleOutline"
                                        Width="20"
                                        Height="20"
                                        VerticalAlignment="Top"
                                        Margin="0,0,10,0"
                                        Foreground="{DynamicResource Studio.Semantic.Warning}" />
            <TextBlock x:Name="MessageLabel"
                       Grid.Column="1"
                       Style="{StaticResource Studio.Dialog.HintStyle}"
                       Text="{DynamicResource lang_unsaved_message}"
                       VerticalAlignment="Top" />
        </Grid>

        <StackPanel Grid.Row="1"
                    Style="{StaticResource Studio.Dialog.FooterStyle}">
            <Button x:Name="SaveButton"
                    Style="{StaticResource Studio.DialogButtonStyle}"
                    Content="{DynamicResource lang_unsaved_save}"
                    IsDefault="True"
                    Click="SaveButton_Click" />
            <Button x:Name="DiscardButton"
                    Style="{StaticResource Studio.DialogButtonStyle}"
                    Content="{DynamicResource lang_unsaved_dont_save}"
                    Click="DiscardButton_Click" />
            <Button x:Name="CancelButton"
                    Style="{StaticResource Studio.DialogButtonStyle}"
                    Margin="0"
                    Content="{DynamicResource lang_unsaved_cancel}"
                    IsCancel="True"
                    Click="CancelButton_Click" />
        </StackPanel>
    </Grid>
</controls:StudioDialogWindow>
```

Code-behind: `public partial class UnsavedChangesView : StudioDialogWindow`, `using RPA.Controls;`,
оверрайд `OnSourceInitialized` **удаляется** (он теперь в базовом классе), `ApplyLocalizedFallbacks`
остаётся без изменений.

---

## 4. План доработок

### Этап 0. Каркас (без перевода окон)

| # | Шаг | Файл |
|---|---|---|
| 0.1 | Новый словарь: `Studio.ButtonStyle`, `Studio.DialogButtonStyle`, `Studio.Dialog.FooterStyle`, `Studio.Dialog.HintStyle`, `Studio.Dialog.HeaderTextStyle`, `Studio.Dialog.TextBoxStyle`, `Studio.DialogWindowStyle` | `AiRpaStudio\Themes\StudioDialogShell.xaml` (новый) |
| 0.2 | Базовый класс окна (`chrome`, скругление, стиль-каркас, `ShowMinimize`/`ShowClose`) | `AiRpaStudio\Controls\StudioDialogWindow.cs` (новый) |
| 0.3 | `HeaderBackground` + hairline + шрифт 14 в полосе заголовка | `AiRpaStudio\Controls\StudioTitleBar.xaml` + `.xaml.cs` |
| 0.4 | Ключ `Studio.PanelHeader` (`AliasKeys` + `SetAliases`) | `AiRpaStudio\Helpers\StudioBrushes.cs` |
| 0.5 | Подключить словарь в `Application.Resources` | `AiRpaStudio\App.xaml` |
| 0.6 | Кнопки заглушки — алиас на общий стиль (ключ сохранить) | `AiRpaStudio\Resources\DesignerEmptyState.xaml` |
| 0.7 | Стражи этапа 0: словарь в списке `ThemedXaml`, новый ключ в палитре, шрифт заголовка 14, chrome уходит из разметки окон | `AiRpaStudio.Tests\` (см. §5) |

Критерий выхода этапа 0: сборка зелёная, студия запускается, заглушка панели документов и все
диалоги внешне **не изменились** (кроме ожидаемых: у заголовка диалога другой фон за счёт
`Studio.PanelHeader` только после этапа 1 — до него полоса остаётся `TitleBarBackground`).

### Этап 1. ПИЛОТ — `Views\UnsavedChangesView.xaml` (+ приёмка)

Почему оно: полный набор элементов (полоса заголовка, иконка-предупреждение, текст, три кнопки
подвала), нет ресайза, нет оффлайн-пути окна ошибки, нет посторонних контролов. Все спорные
решения (шрифт заголовка, `MinWidth` кнопок, отступы) видны на одном экране.

| # | Шаг |
|---|---|
| 1.1 | `UnsavedChangesView.xaml` → `controls:StudioDialogWindow`, разметка по §3.7 |
| 1.2 | Code-behind → `: StudioDialogWindow`, убрать `OnSourceInitialized`/`WindowCorner.Enable` |
| 1.3 | Обновить стражи окна (`UnsavedChangesDialogTests`, `StudioTitleBarTests`, `StudioDialogWindowTests`, `WindowCornerTests`) — перевести с текста разметки на проверку каркаса (§5) |
| 1.4 | Запуск студии из `AiRpaStudio\bin\Debug` (не из `AiRpaStudio.Tests\bin\…`), проверка по чек-листу §7, снимки до/после в двух темах |
| 1.5 | **Приёмка Максима.** Без явного «ок» этап 2 не начинается |

### Этап 2. Остальные окна (по группам, каждая группа — отдельный коммит)

**2.1 Простые подтверждения и ввод** (нет ресайза, 2–3 кнопки):

| Окно | Что убираем | Что добавляем |
|---|---|---|
| `CloseProjectChangesView` | chrome, рамка, `Grid 32/*`, `StudioTitleBar`, `Background/Foreground/FontFamily`, `Height/MinWidth/Margin` у 3 кнопок | каркас, `Studio.Dialog.HintStyle` для текста, кнопки → `Studio.DialogButtonStyle` |
| `LocalsProviderModeView` | то же + `Foreground` у 3 `RadioButton` (наследуется) | кнопки → стиль, подпись → `Studio.Dialog.HintStyle` |
| `BuiltinActivitiesView` | то же | кнопки → стиль, подпись → `Studio.Dialog.HintStyle` |
| `StartScriptView` | то же + инлайновые `Background/BorderBrush/Padding` у `TextBox` | `TextBox` → `Studio.Dialog.TextBoxStyle` |

**2.2 Формы** (поля ввода + кнопка «…» 28 px + «Создать»):

| Окно | Особенности |
|---|---|
| `ProjectCreatorView` | 3 поля → `Studio.Dialog.TextBoxStyle` (многострочное описание: `VerticalContentAlignment="Top"`, `Height` не задавать — `MinHeight 32`), кнопка «…» остаётся 28×28 (`StudioDialogWindowTests.Dialogs_BrowseButtonIsCompact`), «Создать» → `Studio.ButtonStyle` |
| `ActivityCreatorView` | поле имени имя → стиль, путь — `Studio.Dialog.HintStyle`, «Создать» → `Studio.ButtonStyle` |
| `VsTemplateProjectCreatorView` | 2 поля → стиль, `ComboBox` остаётся MaterialDesign (цвета/шрифт наследуются от каркаса), «Создать» → `Studio.ButtonStyle` |

**2.3 Сложные и «особые» окна** (ресайз, длинный текст, оффлайн-путь):

| Окно | Особенности и что нельзя потерять |
|---|---|
| `ProjectCompatibilityView` | `ResizeMode="CanResize"` (база сама оставит кромку 6 px); заголовок в теле → `Studio.Dialog.HeaderTextStyle` (14 `SemiBold` вместо 15); `readonly TextBox` сохраняет `Studio.CodeFontFamily`, `IsReadOnlyCaretVisible`, `IsUndoEnabled=False`, `TextWrapping=Wrap`; кнопки «Копировать»/«Исправить автоматически» → `Studio.DialogButtonStyle` |
| `ErrorView` | **оффлайн-путь `ErrorDialog`**: при падении до `Application.Run` `Application.Current` может быть `null`, `Application.Resources` — недоступны, а палитра подкладывается в `Resources` окна (`ErrorDialog.EnsurePalette`). В `EnsurePalette` добавить: если в `window.Resources` нет `Studio.DialogWindowStyle` — смёржить `Themes\StudioDialogShell.xaml` в `window.Resources` (словарь обязан быть самодостаточным: только `DynamicResource` + `x:Type`, никаких `StaticResource` на чужие словари). Без этого в краш-пути окно останется без каркаса — то есть без кнопки «закрыть». Заголовок в теле → `Studio.Dialog.HeaderTextStyle`; `MessageTextBox` — как в `ProjectCompatibilityView` |

**2.4 Вне перевода (только сверка):**

* `MainView.xaml` — главное окно: **не** переводим на диалоговый каркас. Его шапка (три полосы
  `TitleBarStrip`/`MenuStrip`/`ToolbarStrip`) и док-панели — сам эталон. Проверяем только, что
  кнопки тулбара и панелей не разошлись с `Studio.ButtonStyle` по цветам (править не нужно).
* `DesignerErrorBanner.xaml` — не окно (`UserControl` в дизайнере), вне области. Кнопки баннера —
  плоские иконки без плиты, это осознанное исключение.

### Этап 3. Стражи, документация, финал

| # | Шаг |
|---|---|
| 3.1 | Все стражи из §5 переведены на проверку каркаса; добавлены новые |
| 3.2 | `AiRpaStudio\AGENTS.md`: раздел «Заголовок окон» дополнить — каркас окон `StudioDialogWindow` + `Themes\StudioDialogShell.xaml`, правило «разметка окна = только содержимое», шрифт заголовка 14, кнопки — один стиль |
| 3.3 | Прогон полного набора тестов (`dotnet test AiRpaStudio.Tests` / VS) + ручной проход по всем 11 окнам в двух темах |

---

## 5. Стражи (тесты): что обновить и что добавить

### Обновить (они проверяют текст разметки, который уходит в каркас)

| Тест | Было | Станет |
|---|---|---|
| `StudioTitleBarTests.Dialogs_HaveCustomChromeAndTitleBar` | в XAML каждого окна есть `<controls:StudioTitleBar`, `CaptionHeight="0"`, `GlassFrameThickness="0"`, `CornerRadius="8"`, `<RowDefinition Height="32"` | окно наследует `StudioDialogWindow`; `CaptionHeight = 0`, `GlassFrameThickness = new Thickness(0)`, `StudioPalette.WindowCornerRadius` — в `Controls\StudioDialogWindow.cs`; `StudioTitleBar` — в `Themes\StudioDialogShell.xaml` |
| `StudioTitleBarTests.Dialogs_InstantiateWithCustomTitleBar` | `Grid.GetRow(bar) == 0` | материализация: после `Pump(window)` найти `StudioTitleBar` в визуальном дереве, высота 32, `DockPanel.GetDock(bar) == Dock.Top` |
| `StudioTitleBarTests.TitleBar_UsesPaletteOnly` | ищет `Studio.TitleBarBackground` в XAML | ищет `Studio.TitleBarBackgroundKey` в `StudioTitleBar.xaml.cs` |
| `StudioDialogWindowTests.Dialogs_UsePaletteBackgroundAndForeground`, `.Dialogs_HaveOnePixelFrame` | ключи в XAML окна | ключи в `Themes\StudioDialogShell.xaml` + «каждое окно из списка — `StudioDialogWindow`» |
| `StudioDialogWindowTests.Dialogs_HaveNoHardcodedColors` | — | добавить `AiRpaStudio\Themes\StudioDialogShell.xaml` в список |
| `ThemeAcceptanceTests.ThemedXaml` | — | добавить `AiRpaStudio\Themes\StudioDialogShell.xaml` (зашитые цвета запрещены и там) |
| `UnsavedChangesDialogTests`, `CloseProjectChangesDialogTests`, `StartScriptDialogTests`, `LocalsProviderModeDialogTests`, `BuiltinActivitiesDialogTests`, `ErrorWindowTests` (`View_Xaml_IsThemed`, `View_EnablesWindowCorner`) | `<controls:StudioTitleBar`, `ShowMinimize="False"`, `CornerRadius="8"`, `Background="{DynamicResource Studio.Surface}"`, `WindowCorner.Enable(this)` в code-behind окна | наследование от `StudioDialogWindow`; `ShowMinimize` у диалогов — умолчание базового класса (`false`); `WindowCorner.Enable(this)` — в `StudioDialogWindow.cs` |
| `WindowCornerTests.StudioWindows_EnableWindowCorner` | список окон в `Views\*.xaml.cs` | список = `Controls\StudioDialogWindow.cs` + проверка, что перечисленные окна от него наследуют |
| `DesignerEmptyStateTests` (строка ~129) | шаблон содержит `Studio.EmptyDesigner.ButtonStyle` | ключ сохраняем (§3.6) — тест не меняем |

### Добавить

| Новый страж | Что проверяет |
|---|---|
| `StudioDialogShell_IsSelfContained` | в словаре нет `StaticResource` на другие словари (нужно для оффлайн-пути `ErrorView`) |
| `StudioDialogShell_HasNoImplicitStyles` | все `Style` имеют `x:Key` (иначе поедет вид тулбаров/контролов) |
| `StudioDialogShell_ButtonsMatchEmptyState` | сеттеры `Studio.ButtonStyle` совпадают с эталоном (плита, `CornerRadius=3`, `Padding 12,6`, `FontSize 12`, hover/pressed/disabled) |
| `StudioDialogWindow_SetsChromeInCode` | `CaptionHeight = 0`, `GlassFrameThickness`, `StudioPalette.WindowCornerRadius`, `ResizeMode.NoResize → 0` |
| `StudioTitleBar_TitleFontMatchesPanel` | `FontSize` заголовка = 14 (как `TitleTextBlockStyle` панели), hairline снизу есть |
| `WindowPlate_UsesPaletteRadiusAndClip` | `CornerRadius="8"` + `RoundedClip.Radius="8"` в шаблоне каркаса |
| `AllViews_WindowsAreStudioDialogWindow` | каждое `Window` из `Views\*.xaml` (кроме `MainView`) — `StudioDialogWindow`, в разметке нет `WindowChrome`/`StudioTitleBar`/`Background="{DynamicResource Studio.Surface}"` |

---

## 6. Риски и как закрываем

| Риск | Решение |
|---|---|
| `WindowChrome` в `Style` ломает окна (Freezable, привязанный к окну) | chrome ставит `StudioDialogWindow` кодом, по экземпляру на окно |
| `ErrorView` в краш-пути без `Application.Resources` остаётся без каркаса (и без кнопки «закрыть») | словарь самодостаточен; `ErrorDialog.EnsurePalette` домешивает `StudioDialogShell.xaml` в `Resources` окна; страж `StudioDialogShell_IsSelfContained` |
| Окна фиксированного размера получают кромку ресайза (`ResizeMode=NoResize`, а chrome с 6 px) | `StudioDialogWindow.OnSourceInitialized` снимает кромку, если `ResizeMode == NoResize` |
| Массовая правка стражей «ослепит» набор тестов | новые стражи проверяют материализацию (реальное окно: `StudioTitleBar` в дереве, его фон = `Studio.PanelHeader`), а не только текст |
| Смена темы на лету | всё в шаблоне — `DynamicResource`; `HeaderBackground` — `SetResourceReference`, поэтому новая кисть подхватывается без перезапуска |
| Уход от `MinWidth="120"` сделает кнопки разной ширины | оставлен `Studio.DialogButtonStyle` (та же плита + `MinWidth 120`, `Height 32`) — решение фиксируется на приёмке этапа 1 |
| Заголовок в теле окна меняет размер 15 → 14 (`ErrorView`, `ProjectCompatibilityView`) | осознанно: приводим к размеру заголовка панели; проверяется на приёмке |
| Заглушка панели документов — эталон кнопок — «поедет» от рефакторинга | `DesignerEmptyStateTests` + новый `StudioDialogShell_ButtonsMatchEmptyState` |

---

## 7. Критерии приёмки первого окна (`UnsavedChangesView`)

Запуск только из `AiRpaStudio\bin\Debug` (из `AiRpaStudio.Tests\bin\…` студия запускается без
части зависимостей и даёт ложные ошибки).

1. **Вид**: окно — скруглённая плита (`8`), рамка hairline 1 px; полоса заголовка цвета
   `Dock.PanelHeader` (`#272A33` в тёмной, `#F7F7F7` в светлой) с hairline снизу; заголовок
   Roboto 14; кнопка «свернуть» скрыта, «закрыть» на месте (hover — красный).
2. **Кнопки**: «Сохранить» / «Не сохранять» / «Отмена» визуально идентичны кнопкам заглушки
   панели документов («Создать активность» / «Открыть xaml»): плита `Surface`, hairline, радиус 3,
   Roboto 12, `Padding 12,6`, hover `Hover`, pressed `Selected`, disabled `Opacity 0.4`.
3. **Клавиатура**: Enter = «Сохранить» (`IsDefault`), Esc = «Отмена» (`IsCancel`), Tab обходит
   кнопки, у фокуса видна рамка.
4. **Мышь**: окно тащится за полосу заголовка, крестик и Alt+F4 дают `Cancel`.
5. **Скругление**: Win11 — DWM; Win10 — углы не «квадратятся», содержимое обрезано по скруглению.
6. **Обе темы**: тёмная и светлая; переключение темы в главном окне, затем открытие диалога —
   цвета из новой палитры.
7. **Локализация**: RU и EN подписи (включая fallback-путь `ApplyLocalizedFallbacks`) на месте.
8. **Тесты**: `dotnet test` зелёный, обновлённые стражи §5 проходят, новые — тоже.
9. **Снимки** до/после в обеих темах приложены к приёмке.

Только после «ок» по этому чек-листу начинается этап 2.

---

## 8. Сводка по файлам

| Файл | Действие |
|---|---|
| `AiRpaStudio\Themes\StudioDialogShell.xaml` | новый (каркас окна + кнопки + поля + подписи) |
| `AiRpaStudio\Controls\StudioDialogWindow.cs` | новый (базовый класс окна) |
| `AiRpaStudio\Controls\StudioTitleBar.xaml`, `.xaml.cs` | правка (фон полосы, hairline, шрифт 14, DP `HeaderBackground`) |
| `AiRpaStudio\Helpers\StudioBrushes.cs` | правка (ключ `Studio.PanelHeader`) |
| `AiRpaStudio\App.xaml` | правка (подключение словаря) |
| `AiRpaStudio\Resources\DesignerEmptyState.xaml` | правка (кнопки → алиас общего стиля) |
| `AiRpaStudio\Views\UnsavedChangesView.xaml`, `.xaml.cs` | этап 1 (пилот) |
| `AiRpaStudio\Views\CloseProjectChangesView`, `LocalsProviderModeView`, `BuiltinActivitiesView`, `StartScriptView` | этап 2.1 |
| `AiRpaStudio\Views\ProjectCreatorView`, `ActivityCreatorView`, `VsTemplateProjectCreatorView` | этап 2.2 |
| `AiRpaStudio\Views\ProjectCompatibilityView`, `ErrorView` + `Helpers\ErrorDialog.cs` (`EnsurePalette`) | этап 2.3 |
| `AiRpaStudio\Views\MainView.xaml`, `DesignerErrorBanner.xaml` | без изменений (сверка) |
| `AiRpaStudio.Tests\*.cs` (см. §5) | обновление стражей + новые стражи |
| `AiRpaStudio\AGENTS.md` | раздел про каркас окон |
