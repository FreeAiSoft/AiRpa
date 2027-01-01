using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace RPA.Helpers
{
    /// <summary>
    /// Оформление меню студии: собственный шаблон меню, панель пунктов и стиль контейнера пункта — на
    /// палитре <see cref="StudioPalette"/>. Единственная точка рецепта: контекстные меню дизайнера
    /// (<see cref="Apply"/>), верхняя полоса (<see cref="ApplyBar"/>) и панели со своим XAML-шаблоном
    /// (ключи <see cref="MenuItemStyleKey"/> / <see cref="MenuSeparatorStyleKey"/>).
    /// <para>
    /// Почему локальных <c>Background</c>/<c>Foreground</c> недостаточно (регресс «белое меню с белыми
    /// буквами» в таблицах «Переменные»/«Аргументы»):
    /// </para>
    /// <list type="number">
    /// <item>Меню живёт в popup — вне визуального дерева дизайнера, поэтому ни один проход темы
    /// (<see cref="WfDesignerTheme.Apply"/>, <see cref="WfVisualTreeThemer"/>) до него не доезжает: popup
    /// не является потомком <c>DesignerView</c>.</item>
    /// <item>Рисуют меню чужие шаблоны: в <c>App.xaml</c> подключён <c>MaterialDesign2.Defaults.xaml</c> с
    /// неявными стилями <c>ContextMenu</c>/<c>MenuItem</c>, а в чистом процессе — системный Aero2. Их
    /// подсветка строится от <c>Foreground</c> (полупрозрачная светлая накладка на тёмной теме), углы,
    /// рамку и тень рисует шаблон, а не наши кисти.</item>
    /// </list>
    /// <para>
    /// Отсюда две точки правды: <see cref="Apply"/> (собственные шаблоны + кисти палитры, вызывается
    /// фабрикой <see cref="WfDesignerTheme.CreateEditingContextMenu"/> и перекраской
    /// <see cref="WfDesignerTheme.RecolorEditingContextMenu"/>) и <see cref="Hook"/> — общий проход для
    /// меню, созданных не нами (контекстные меню самого WF-дизайнера). Проход ставится на класс
    /// <see cref="ContextMenu"/> и срабатывает по <see cref="ContextMenu.OpenedEvent"/>, но
    /// применяется только к меню, чья цепочка родителей доходит до поверхности дизайнера: меню
    /// AvalonDock, дерева проекта и чата живут на своих стилях.
    /// </para>
    /// <para>
    /// Цвета берутся только из <see cref="StudioPalette"/>: поверхность <c>Surface</c>, hairline
    /// <c>SeparatorStrong</c>, подсветка <c>Hover</c>, недоступный пункт <c>ForegroundMuted</c>. Тень
    /// (<see cref="ContextMenu.HasDropShadow"/>) выключена: она даёт светлый прямоугольник поверх тёмной
    /// темы. Шаблоны кэшируются по палитре, поэтому повторное применение не пересоздаёт дерево.
    /// </para>
    /// <para>
    /// Геометрия эталона — открытые константы класса (<see cref="MenuPadding"/>,
    /// <see cref="MenuCornerRadius"/>, <see cref="ItemPaddingHorizontal"/>, <see cref="ItemPaddingVertical"/>,
    /// <see cref="ItemCornerRadius"/>, <see cref="GestureMargin"/>, <see cref="SubmenuArrowWidth"/>,
    /// <see cref="SubmenuArrowHeight"/>): по ним же сверяются XAML-панели и тесты. Барный слой
    /// (<see cref="ApplyBar"/>) шапки полосы не перестилизует — эталонный стиль получают
    /// только выпадающие пункты, вложенные подменю и разделители.
    /// </para>
    /// </summary>
    internal static class StudioMenuTheme
    {
        /// <summary>Имя корневой рамки меню в шаблоне (по нему части шаблона находят тесты и диагностика).</summary>
        internal const string MenuBorderPartName = "StudioContextMenuBorder";

        /// <summary>Имя рамки пункта в шаблоне пункта.</summary>
        internal const string MenuItemBorderPartName = "StudioMenuItemBorder";

        /// <summary>Часть шаблона пункта, в которую <see cref="MenuItem"/> помещает подменю.</summary>
        private const string MenuItemPopupPartName = "PART_Popup";

        /// <summary>Шеврон подменю: показывается справа у пунктов, имеющих вложенные элементы.</summary>
        internal const string SubmenuArrowPartName = "SubmenuArrow";

        /// <summary>
        /// Ключ ресурса приложения с эталонным стилем пункта меню: на него ссылаются XAML-панели
        /// (<c>BasedOn</c>) и меню, собранные кодом — см. <see cref="PublishResources(StudioThemeColors)"/>.
        /// </summary>
        internal const string MenuItemStyleKey = "Studio.MenuItemStyle";

        /// <summary>Ключ ресурса приложения с эталонным стилем разделителя меню.</summary>
        internal const string MenuSeparatorStyleKey = "Studio.MenuSeparatorStyle";

        // Геометрия эталона: единый источник для шаблонов меню, барного слоя, XAML-панелей и стражей
        // (замеры снимка контекстного меню WF-дизайнера — §1.2 плана Menu_Style_Unification_Plan.md).

        /// <summary>Внутренние отступы рамки меню (пункты не касаются hairline).</summary>
        internal const double MenuPadding = 4d;

        /// <summary>Скругление рамки меню — как у панелей студии.</summary>
        internal const double MenuCornerRadius = StudioPalette.MenuCornerRadius;

        /// <summary>Горизонтальный отступ пункта: текст не липнет к краю меню.</summary>
        internal const double ItemPaddingHorizontal = 12d;

        /// <summary>Вертикальный отступ пункта.</summary>
        internal const double ItemPaddingVertical = 6d;

        /// <summary>Скругление подложки пункта (подсветка наведения).</summary>
        internal const double ItemCornerRadius = StudioPalette.TabCornerRadius;

        /// <summary>Отступ текста жеста клавиатуры от заголовка.</summary>
        internal const double GestureMargin = 24d;

        /// <summary>Ширина шеврона подменю.</summary>
        internal const double SubmenuArrowWidth = 5d;

        /// <summary>Высота шеврона подменю.</summary>
        internal const double SubmenuArrowHeight = 7d;

        /// <summary>Шаблоны на палитру: заморожены и переиспользуются между меню и сменами темы.</summary>
        private static readonly ConditionalWeakTable<StudioThemeColors, MenuTheme> ThemeCache =
            new ConditionalWeakTable<StudioThemeColors, MenuTheme>();

        /// <summary>Панели пунктов, у которых уже подписан <see cref="ItemContainerGenerator.ItemsChanged"/>.</summary>
        private static readonly ConditionalWeakTable<ItemsControl, ItemsHook> ItemsHooks =
            new ConditionalWeakTable<ItemsControl, ItemsHook>();

        /// <summary>Палитра, которой уже оформлено меню (повторное открытие не пересобирает шаблоны).</summary>
        private static readonly ConditionalWeakTable<ContextMenu, PaletteMark> Applied =
            new ConditionalWeakTable<ContextMenu, PaletteMark>();

        /// <summary>
        /// Палитра, которой оформлена верхняя полоса (<see cref="Menu"/>): общего прохода у полосы нет,
        /// поэтому её палитра помнится отдельно — по ней поздние пункты и разделители подменю получают
        /// тот же стиль (см. <see cref="ApplyBar"/>).
        /// </summary>
        private static readonly ConditionalWeakTable<Menu, PaletteMark> BarApplied =
            new ConditionalWeakTable<Menu, PaletteMark>();

        private static bool _hooked;

        /// <summary>Общий проход по меню дизайнера подключён (для тестов и диагностики).</summary>
        internal static bool IsHooked => _hooked;

        /// <summary>
        /// Ставит меню на палитру: собственный шаблон меню, панель пунктов и стиль контейнера пункта.
        /// Безопасно вызывать многократно (фабрика, каждое открытие, смена темы).
        /// </summary>
        internal static void Apply(ContextMenu menu, StudioThemeColors palette, bool explicitPalette = true)
        {
            if (menu == null)
            {
                return;
            }

            StudioThemeColors colors = palette ?? StudioPalette.Dark;
            MenuTheme theme = ThemeFor(colors);

            menu.Background = WfThemeStyles.Brush(colors.Surface);
            menu.Foreground = WfThemeStyles.Brush(colors.Foreground);
            menu.BorderBrush = WfThemeStyles.Brush(colors.SeparatorStrong);
            menu.BorderThickness = new Thickness(1);
            menu.FontFamily = WfThemeStyles.Font;
            menu.FontSize = WfThemeStyles.FontSize;

            // Тень даёт светлый прямоугольник поверх тёмной темы: меню приподнято hairline-рамкой, как
            // остальные поверхности студии.
            menu.HasDropShadow = false;

            menu.Template = theme.MenuTemplate;
            menu.ItemsPanel = theme.ItemsPanel;

            // ItemContainerStyle на меню ставить нельзя: ItemsControl применяет его к каждому
            // контейнеру, а Separator — свой контейнер, и стиль с TargetType=MenuItem роняет открытие
            // меню (InvalidOperationException «Стиль … не может применяться к …»). Поэтому стиль
            // раздаётся элементам, а для контейнеров, созданных генератором, работает селектор.
            menu.ItemContainerStyle = null;
            menu.ItemContainerStyleSelector = theme.ItemSelector;

            ApplyChildren(menu, theme, keepItemStyles: false);
            HookItems(menu);

            Mark(menu, colors, explicitPalette);
        }

        /// <summary>
        /// Оформляет верхнюю полосу меню (<see cref="Menu"/>): шапки полосы остаются на своих
        /// XAML-шаблонах (вид полосы не меняется), а выпадающие пункты, вложенные подменю и разделители
        /// получают эталонный стиль.
        /// <para>
        /// <see cref="ItemsControl.ItemContainerStyleSelector"/> ставится не на само меню, а на каждый
        /// пункт первого уровня: селектор меню раздал бы эталонный стиль и шапкам полосы, а у них
        /// собственный вид (плоский hover, <c>ContentPresenter Margin 8,0,8,0</c>).
        /// </para>
        /// </summary>
        internal static void ApplyBar(Menu menu, StudioThemeColors palette = null)
        {
            if (menu == null)
            {
                return;
            }

            StudioThemeColors colors = ColorsOf(palette);
            MenuTheme theme = ThemeFor(colors);

            // Шапки полосы (пункты первого уровня) не перестилизуются: их вид задан XAML-шаблонами по роли.
            ApplyChildren(menu, theme, keepItemStyles: true);
            HookItems(menu);

            MarkBar(menu, colors);
        }

        /// <summary>
        /// Кладёт эталонные стили пункта и разделителя в ресурсы приложения под ключами
        /// <see cref="MenuItemStyleKey"/> и <see cref="MenuSeparatorStyleKey"/>: по ним XAML-панели
        /// (например «Недавние проекты» в верхнем меню) строят свои стили через <c>BasedOn</c>.
        /// Вызывается из <see cref="WfDesignerTheme.ApplyToApplication()"/> — на старте и на каждой
        /// смене темы.
        /// </summary>
        internal static void PublishResources(StudioThemeColors palette)
        {
            PublishResources(Application.Current?.Resources, palette);
        }

        /// <summary>Кладёт эталонные стили в указанный словарь (тесты и словари помимо ресурсов приложения).</summary>
        internal static void PublishResources(ResourceDictionary target, StudioThemeColors palette)
        {
            if (target == null)
            {
                return;
            }

            MenuTheme theme = ThemeFor(ColorsOf(palette));
            target[MenuItemStyleKey] = theme.ItemStyle;
            target[MenuSeparatorStyleKey] = theme.SeparatorStyle;
        }


        /// <summary>
        /// Оборачивает стиль, объявленный в XAML (например контейнерный стиль «Недавних проектов»), в эталон:
        /// база — стиль пункта текущей палитры, пользовательская часть — сеттеры и <see cref="EventSetter"/>
        /// объявленного стиля.
        /// <para>
        /// Почему базу подставляет код, а не <c>BasedOn="{DynamicResource Studio.MenuItemStyle}"</c>:
        /// <see cref="Style.BasedOn"/> — обычное свойство, а не <see cref="DependencyProperty"/>, и
        /// DynamicResource в нём роняет разбор XAML («DynamicResourceExtension может быть задан только для
        /// DependencyProperty»). Обёртка собирается заново на каждой смене темы: <see cref="Style.BasedOn"/>
        /// у запечатанного стиля не меняется, а пункты обязаны перейти на кисти новой палитры.
        /// </para>
        /// <para>
        /// В объявленном стиле допустимы сеттеры с привязками, литералами и обработчики событий: кисти
        /// (в том числе <c>{DynamicResource …}</c>) задаёт база — эталон палитры.
        /// </para>
        /// </summary>
        /// <param name="declared">Стиль из XAML; <c>null</c> — оборачивать нечего.</param>
        /// <param name="palette">Палитра (<c>null</c> — активная тема студии).</param>
        internal static Style Rebase(Style declared, StudioThemeColors palette)
        {
            if (declared == null)
            {
                return null;
            }

            MenuTheme theme = ThemeFor(ColorsOf(palette));
            Style rebased = new Style(declared.TargetType ?? typeof(MenuItem), theme.ItemStyle);

            foreach (SetterBase setterBase in declared.Setters)
            {
                if (setterBase is EventSetter eventSetter)
                {
                    rebased.Setters.Add(new EventSetter(eventSetter.Event, eventSetter.Handler));
                }
                else if (setterBase is Setter setter)
                {
                    rebased.Setters.Add(new Setter(setter.Property, setter.Value));
                }
            }

            return rebased;
        }

        /// <summary>
        /// Рамка выпадающей панели меню: поверхность, hairline, скругление и padding эталона. Живая копия
        /// той части шаблонов, которую тесты сверяют с геометрией (<see cref="MenuPadding"/> и др.).
        /// </summary>
        internal static Border MenuPanel(StudioThemeColors palette)
        {
            Border panel = new Border();
            ApplyPanelChrome(panel, ColorsOf(palette));
            return panel;
        }

        /// <summary>Панель пунктов меню: вертикальная, <c>IsItemsHost</c>, одна на палитру.</summary>
        internal static ItemsPanelTemplate MenuItemsPanel(StudioThemeColors palette)
        {
            return ThemeFor(ColorsOf(palette)).ItemsPanel;
        }

        /// <summary>Эталонный стиль пункта меню (тот же, что по ключу <see cref="MenuItemStyleKey"/>).</summary>
        internal static Style MenuItemStyle(StudioThemeColors palette)
        {
            return ThemeFor(ColorsOf(palette)).ItemStyle;
        }

        /// <summary>Эталонный стиль разделителя меню (тот же, что по ключу <see cref="MenuSeparatorStyleKey"/>).</summary>
        internal static Style MenuSeparatorStyle(StudioThemeColors palette)
        {
            return ThemeFor(ColorsOf(palette)).SeparatorStyle;
        }

        /// <summary>Селектор стиля контейнеров меню: пункт — эталон, разделитель — своя линия.</summary>
        internal static StyleSelector MenuItemStyleSelector(StudioThemeColors palette)
        {
            return ThemeFor(ColorsOf(palette)).ItemSelector;
        }

        /// <summary>Палитра по умолчанию: явная, иначе активная тема студии.</summary>
        private static StudioThemeColors ColorsOf(StudioThemeColors palette)
        {
            return palette ?? StudioPalette.Active ?? StudioPalette.Dark;
        }

        /// <summary>
        /// Живая рамка панели меню: поверхность, hairline <c>SeparatorStrong</c> 1 px, скругление
        /// <see cref="MenuCornerRadius"/> и padding <see cref="MenuPadding"/>.
        /// </summary>
        private static void ApplyPanelChrome(Border panel, StudioThemeColors palette)
        {
            panel.Background = WfThemeStyles.Brush(palette.Surface);
            panel.BorderBrush = WfThemeStyles.Brush(palette.SeparatorStrong);
            panel.BorderThickness = new Thickness(1);
            panel.CornerRadius = new CornerRadius(MenuCornerRadius);
            panel.Padding = new Thickness(MenuPadding);
            panel.SnapsToDevicePixels = true;
        }

        /// <summary>
        /// Та же рамка для шаблона (<see cref="FrameworkElementFactory"/>). Один набор констант и токенов
        /// с <see cref="ApplyPanelChrome"/>: меню, подменю и тесты не разъезжаются по геометрии.
        /// </summary>
        private static FrameworkElementFactory CreatePanelFactory(StudioThemeColors palette, string name)
        {
            FrameworkElementFactory panel = string.IsNullOrEmpty(name)
                ? new FrameworkElementFactory(typeof(Border))
                : new FrameworkElementFactory(typeof(Border), name);

            panel.SetValue(Border.BackgroundProperty, WfThemeStyles.Brush(palette.Surface));
            panel.SetValue(Border.BorderBrushProperty, WfThemeStyles.Brush(palette.SeparatorStrong));
            panel.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            panel.SetValue(Border.CornerRadiusProperty, new CornerRadius(MenuCornerRadius));
            panel.SetValue(Border.PaddingProperty, new Thickness(MenuPadding));
            panel.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            return panel;
        }

        /// <summary>Палитра, которой оформлена верхняя полоса (для добранных пунктов и разделителей).</summary>
        private static void MarkBar(Menu menu, StudioThemeColors palette)
        {
            if (BarApplied.TryGetValue(menu, out PaletteMark mark))
            {
                mark.Palette = palette;
                return;
            }

            BarApplied.Add(menu, new PaletteMark { Palette = palette });
        }

        /// <summary>
        /// Доводит до палитры уже материализованное меню: светлые плашки чужого шаблона (если они всё-таки
        /// пролезли внутрь) гасятся к поверхности, текст остаётся читаемым. Вызывается из общего прохода
        /// после того, как меню открылось и шаблон применён.
        /// </summary>
        internal static void PaintMaterialized(ContextMenu menu, StudioThemeColors palette)
        {
            if (menu == null || palette == null)
            {
                return;
            }

            WfThemeStyles.NeutralizeLightBrushes(menu, palette, stopAtItemContainers: true);

            // Текст пунктов наследуется от стиля, поэтому здесь только верхнеуровневая страховка:
            // чужой шаблон мог оставить локальный светлый Foreground на самом меню.
            if (menu.ReadLocalValue(Control.ForegroundProperty) is SolidColorBrush foreground
                && !IsPaletteColor(palette, foreground.Color))
            {
                menu.Foreground = WfThemeStyles.Brush(palette.Foreground);
            }

            // Последний проход по дереву меню: разделители, которых в момент Apply ещё не было (WF
            // наполняет своё меню в ответ на Opened), и уже нарисованные чужим шаблоном линии — на
            // кисть палитры. Тот же приём, что WfThemeStyles.NeutralizeLightBrushes для дерева дизайнера.
            MenuTheme theme = ThemeFor(palette);
            ApplyChildren(menu, theme, keepItemStyles: false);
            PaintSeparatorLines(menu, theme);
        }

        /// <summary>
        /// Раздаёт эталонный стиль пунктам и разделителям, обходя дерево рекурсивно (вложенные подменю).
        /// <c>keepItemStyles: true</c> — только для пунктов первого уровня верхней полосы: их вид задан
        /// XAML-шаблонами по роли, поэтому их собственный стиль не подменяется (см. <see cref="ApplyBar"/>).
        /// <para>
        /// Явно, а не через <see cref="ItemsControl.ItemContainerStyleSelector"/>: <see cref="MenuItem"/> и
        /// <see cref="Separator"/> — свои контейнеры (<c>IsItemItsOwnContainerOverride</c>), и WPF селектор
        /// для них не спрашивает. Из-за этого разделитель вложенного подменю оставался на чужом неявном
        /// стиле и рисовал линию цветом чужого делителя, а не палитрой.
        /// </para>
        /// </summary>
        private static void ApplyChildren(ItemsControl parent, MenuTheme theme, bool keepItemStyles)
        {
            if (parent == null)
            {
                return;
            }

            foreach (object item in parent.Items)
            {
                if (item is MenuItem menuItem)
                {
                    // Шапки верхней полосы (keepItemStyles) сохраняют свои XAML-шаблоны по роли.
                    if (!keepItemStyles && !ReferenceEquals(menuItem.Style, theme.ItemStyle))
                    {
                        menuItem.Style = theme.ItemStyle;
                    }

                    // Чужой ItemContainerStyle у подменю — та же мина, что и у меню: он применяется к
                    // любому контейнеру, а разделитель — свой контейнер, и стиль с TargetType=MenuItem
                    // роняет открытие подменю. Наш стиль не трогаем.
                    if (menuItem.ItemContainerStyle != null
                        && !WfThemeStyles.IsThemed(menuItem.ItemContainerStyle))
                    {
                        menuItem.ItemContainerStyle = null;
                    }

                    menuItem.ItemContainerStyleSelector = theme.ItemSelector;
                    ApplyChildren(menuItem, theme, keepItemStyles: false);
                    HookItems(menuItem);
                    continue;
                }

                if (item is Separator separator && !ReferenceEquals(separator.Style, theme.SeparatorStyle))
                {
                    separator.Style = theme.SeparatorStyle;
                }
            }
        }

        /// <summary>
        /// Докрашивает линии разделителей, которые уже успели материализоваться: стиль ставится и после
        /// отрисовки, но линию могли нарисовать чужим шаблоном, а у чужого типа-разделителя (WF мог бы
        /// принести свой) стиль с <c>TargetType=Separator</c> вообще не применить — тогда красится только линия.
        /// </summary>
        private static void PaintSeparatorLines(ItemsControl parent, MenuTheme theme)
        {
            if (parent == null)
            {
                return;
            }

            foreach (object item in parent.Items)
            {
                if (item is MenuItem menuItem)
                {
                    PaintSeparatorLines(menuItem, theme);
                    continue;
                }

                if (!IsSeparatorItem(item) || !(item is FrameworkElement element))
                {
                    continue;
                }

                foreach (Border line in VisualChildrenOf(element).OfType<Border>())
                {
                    if (!ReferenceEquals(line.Background, theme.SeparatorLineBrush))
                    {
                        line.Background = theme.SeparatorLineBrush;
                    }
                }
            }
        }

        /// <summary>
        /// Пункт-разделитель: штатный <see cref="Separator"/> или (страховка) чужой тип с «Separator» в
        /// имени — WF мог бы принести собственный разделитель.
        /// </summary>
        private static bool IsSeparatorItem(object item)
        {
            return item is Separator
                || (item != null
                    && item.GetType().Name.IndexOf("Separator", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>Прямые визуальные дети элемента (части уже применённого шаблона).</summary>
        private static IEnumerable<DependencyObject> VisualChildrenOf(DependencyObject element)
        {
            int count = element is Visual ? VisualTreeHelper.GetChildrenCount(element) : 0;

            for (int index = 0; index < count; index++)
            {
                yield return VisualTreeHelper.GetChild(element, index);
            }
        }

        /// <summary>
        /// Подписка на изменение состава пунктов: WF наполняет меню в ответ на <c>Opened</c> — то есть
        /// после того, как <see cref="Apply"/> уже отработал. Без подписки добавленный позже разделитель
        /// остаётся на чужом стиле до следующего открытия меню.
        /// </summary>
        private static void HookItems(ItemsControl itemsControl)
        {
            if (itemsControl == null || ItemsHooks.TryGetValue(itemsControl, out _))
            {
                return;
            }

            var hook = new ItemsHook(itemsControl);
            ItemsHooks.Add(itemsControl, hook);
            itemsControl.ItemContainerGenerator.ItemsChanged += hook.OnItemsChanged;
        }

        /// <summary>Шаблоны палитры (создаются один раз на палитру).</summary>
        private static MenuTheme ThemeFor(StudioThemeColors palette)
        {
            return ThemeCache.GetValue(palette, key => new MenuTheme(key));
        }


        /// <summary>
        /// Подключает общий проход по контекстным меню поверхности дизайнера. Идемпотентно: ставится один
        /// раз на процесс (старт приложения и каждая смена темы — один и тот же вызов).
        /// </summary>
        internal static void Hook()
        {
            if (_hooked)
            {
                return;
            }

            _hooked = true;

            // Меню самого WF открывается правым кликом: ContextMenuOpening приходит ДО показа, поэтому
            // шаблоны успевают стать нашими до первой раскладки popup. Это важно для меню с чужим
            // ItemContainerStyle и разделителями: генератор контейнеров падает на несовпадении
            // TargetType, если стиль ещё чужой (см. Apply — свой стиль раздаётся селектором).
            EventManager.RegisterClassHandler(
                typeof(FrameworkElement),
                ContextMenuService.ContextMenuOpeningEvent,
                new ContextMenuEventHandler(OnMenuOpening),
                handledEventsToo: true);

            // Меню, открытые программно (IsOpen = true), ContextMenuOpening не поднимают: их добирает
            // проход по Opened — уже после показа, но до отрисовки содержимого.
            EventManager.RegisterClassHandler(
                typeof(ContextMenu),
                ContextMenu.OpenedEvent,
                new RoutedEventHandler(OnMenuOpened),
                handledEventsToo: true);
        }

        /// <summary>Меню дизайнера темизируется до показа: правый клик поднимает событие раньше popup.</summary>
        private static void OnMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (sender is FrameworkElement target)
            {
                PrepareOpen(target.ContextMenu, target);
            }
        }

        /// <summary>
        /// Готовит меню дизайнера к открытию: шаблоны и стили ставятся до первой раскладки popup.
        /// Нужно для меню с чужим <see cref="ItemsControl.ItemContainerStyle"/> и разделителями: генератор
        /// контейнеров падает на несовпадении <see cref="Style.TargetType"/>, если стиль ещё чужой.
        /// </summary>
        internal static void PrepareOpen(ContextMenu menu, DependencyObject target)
        {
            if (menu == null || target == null || !IsDesignerElement(target))
            {
                return;
            }

            Apply(menu, StudioPalette.Active, explicitPalette: false);
        }

        /// <summary>Подключён ли к меню общий проход (по какой палитре оформлено).</summary>
        internal static StudioThemeColors PaletteOf(ContextMenu menu)
        {
            return menu != null && Applied.TryGetValue(menu, out PaletteMark mark) ? mark.Palette : null;
        }

        /// <summary>
        /// Общий проход по контекстному меню поверхности дизайнера. Подписка — на класс
        /// <see cref="ContextMenu"/> по <see cref="ContextMenu.OpenedEvent"/>.
        /// <para>
        /// Почему не <see cref="FrameworkElement.LoadedEvent"/>: меню — ребёнок popup, и его
        /// <c>Loaded</c> не доставляется обработчикам класса (проверено: элемент загружен, обработчик
        /// класса не вызван). <c>Opened</c> приходит на каждое открытие, до отрисовки — меню сразу
        /// рисуется шаблоном палитры, без вспышки чужого стиля.
        /// </para>
        /// </summary>
        private static void OnMenuOpened(object sender, RoutedEventArgs e)
        {
            if (!(sender is ContextMenu menu) || !IsOnDesignerSurface(menu))
            {
                return;
            }

            StudioThemeColors palette = StudioPalette.Active;

            if (Applied.TryGetValue(menu, out PaletteMark mark)
                && mark.ExplicitPalette
                && !ReferenceEquals(mark.Palette, palette))
            {
                // Палитру этого меню задал его владелец (фабрика и перекраска сервиса): общий проход её
                // не перебивает, а только доводит материализованные части до той же палитры.
                SchedulePaint(menu, mark.Palette);
                return;
            }

            Apply(menu, palette, explicitPalette: false);
            SchedulePaint(menu, palette);
        }

        /// <summary>
        /// Гашение светлых плашек чужого шаблона следующим проходом диспетчера: шаблон применяется к
        /// popup-дереву асинхронно, и в момент открытия материализованных частей ещё нет.
        /// </summary>
        private static void SchedulePaint(ContextMenu menu, StudioThemeColors palette)
        {
            Dispatcher dispatcher = menu?.Dispatcher;
            if (dispatcher == null)
            {
                return;
            }

            _ = dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(() => PaintMaterialized(menu, palette)));
        }

        /// <summary>
        /// Меню принадлежит поверхности дизайнера: либо его <see cref="ContextMenu.PlacementTarget"/>
        /// (элемент, на котором меню открыли), либо цепочка его собственных родителей доходит до
        /// <c>DesignerView</c> или до контрола WF.
        /// </summary>
        internal static bool IsOnDesignerSurface(ContextMenu menu)
        {
            return IsDesignerElement(menu.PlacementTarget) || IsDesignerElement(menu);
        }

        private static bool IsDesignerElement(DependencyObject element)
        {
            for (DependencyObject current = element; current != null; current = ParentOf(current))
            {
                if (current is FrameworkElement named
                    && string.Equals(named.Name, WfDesignerTheme.DesignerViewElementName, StringComparison.Ordinal))
                {
                    return true;
                }

                string type = current.GetType().FullName ?? string.Empty;

                // Контролы WF (DesignerView, WorkflowViewElement, PropertyInspectorView, редакторы значений)
                // объявлены в System.Activities.Presentation — их меню принадлежат дизайнеру.
                if (type.StartsWith("System.Activities.Presentation", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static DependencyObject ParentOf(DependencyObject element)
        {
            if (element == null)
            {
                return null;
            }

            DependencyObject parent = LogicalTreeHelper.GetParent(element);
            if (parent == null && element is Visual)
            {
                parent = VisualTreeHelper.GetParent(element);
            }

            return parent;
        }

        private static void Mark(ContextMenu menu, StudioThemeColors palette, bool explicitPalette)
        {
            if (Applied.TryGetValue(menu, out PaletteMark mark))
            {
                mark.Palette = palette;
                mark.ExplicitPalette |= explicitPalette;
                return;
            }

            Applied.Add(menu, new PaletteMark { Palette = palette, ExplicitPalette = explicitPalette });
        }

        private static bool IsPaletteColor(StudioThemeColors palette, Color color)
        {
            foreach (Color token in palette.Tokens.Values)
            {
                if (token == color)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Шаблон меню: рамка палитры с hairline и <see cref="ItemsPresenter"/> внутри.</summary>
        private static ControlTemplate CreateMenuTemplate(StudioThemeColors palette)
        {
            FrameworkElementFactory border = CreatePanelFactory(palette, MenuBorderPartName);

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ItemsPresenter));
            presenter.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            border.AppendChild(presenter);

            ControlTemplate template = new ControlTemplate(typeof(ContextMenu)) { VisualTree = border };
            template.Seal();
            return template;
        }

        /// <summary>
        /// Панель пунктов: вертикальный <see cref="StackPanel"/> с <c>IsItemsHost</c>. Без собственной
        /// панели <see cref="ItemsPresenter"/> в нашем шаблоне не рисует пункты вовсе (панель приходит из
        /// стиля чужого словаря).
        /// </summary>
        private static ItemsPanelTemplate CreateItemsPanel()
        {
            FrameworkElementFactory panel = new FrameworkElementFactory(typeof(StackPanel));
            panel.SetValue(StackPanel.OrientationProperty, Orientation.Vertical);
            panel.SetValue(Panel.IsItemsHostProperty, true);

            ItemsPanelTemplate template = new ItemsPanelTemplate(panel);
            template.Seal();
            return template;
        }

        /// <summary>
        /// Стиль контейнера пункта: собственный шаблон (рамка палитры + заголовок + жест + popup подменю),
        /// подсветка <c>Hover</c>, недоступный пункт — <c>ForegroundMuted</c>.
        /// <para>
        /// Собственный шаблон обязателен: в шаблонах MaterialDesign/Aero2 подсветка и «ripple» строятся от
        /// <c>Foreground</c>, поэтому в тёмной теме наведение давало светлую накладку, а текст на ней —
        /// белый по белому.
        /// </para>
        /// </summary>
        private static Style CreateItemStyle(StudioThemeColors palette)
        {
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border), MenuItemBorderPartName);
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(ItemCornerRadius));
            border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));
            border.AppendChild(grid);

            // Иконка | заголовок | жест клавиатуры — та же раскладка, что у стандартного пункта меню.
            grid.AppendChild(CreateColumn(GridUnitType.Auto));
            grid.AppendChild(CreateColumn(GridUnitType.Star));
            grid.AppendChild(CreateColumn(GridUnitType.Auto));
            grid.AppendChild(CreateColumn(GridUnitType.Auto));

            FrameworkElementFactory icon = CreatePresenter("Icon", 0);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            grid.AppendChild(icon);

            FrameworkElementFactory header = CreatePresenter("Header", 1);
            header.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            header.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            grid.AppendChild(header);

            FrameworkElementFactory gesture = CreatePresenter("InputGestureText", 2);
            gesture.SetValue(FrameworkElement.MarginProperty, new Thickness(GestureMargin, 0, 0, 0));
            gesture.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            gesture.SetValue(TextElement.ForegroundProperty, WfThemeStyles.Brush(palette.ForegroundMuted));
            grid.AppendChild(gesture);
            // Шеврон подменю: виден только у пунктов-подкатегорий (MenuItem.Role == SubmenuHeader /
            // TopLevelHeader). Видимостью управляют триггеры шаблона, а не привязка к данным.
            grid.AppendChild(CreateSubmenuArrow(palette));

            // Подменю: пункт сам наполняет эту часть шаблона, поэтому пункты с вложенными элементами
            // (например «Удалить переменную» с подтверждением) не потеряют своё поведение.
            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup), MenuItemPopupPartName);
            popup.SetValue(Grid.ColumnProperty, 3);
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Right);
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.FocusableProperty, false);
            popup.SetValue(
                Popup.IsOpenProperty,
                new TemplateBindingExtension(MenuItem.IsSubmenuOpenProperty));
            // Вложенные пункты подменю рисуются ItemsPresenter внутри PART_Popup: пустой Popup
            // не показывает Items родительского MenuItem (регресс «подпункты точек останова/заметок исчезли»).
            FrameworkElementFactory submenuBorder = CreatePanelFactory(palette, null);

            FrameworkElementFactory submenuScroll = new FrameworkElementFactory(typeof(ScrollViewer));
            submenuScroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
            submenuScroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            submenuScroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);

            FrameworkElementFactory submenuItems = new FrameworkElementFactory(typeof(ItemsPresenter));
            submenuItems.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);

            submenuScroll.AppendChild(submenuItems);
            submenuBorder.AppendChild(submenuScroll);
            popup.AppendChild(submenuBorder);
            grid.AppendChild(popup);

            Style style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(Control.TemplateProperty, SealItemTemplate(border)));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, WfThemeStyles.Brush(palette.Foreground)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(ItemPaddingHorizontal, ItemPaddingVertical, ItemPaddingHorizontal, ItemPaddingVertical)));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, WfThemeStyles.Font));
            style.Setters.Add(new Setter(Control.FontSizeProperty, WfThemeStyles.FontSize));

            // Наведение и подсветка клавиатурой — Hover палитры; шаблоны чужого словаря вместо этого
            // накладывали полупрозрачный Foreground.
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, WfThemeStyles.Brush(palette.Hover)));
            style.Triggers.Add(hover);

            Trigger highlighted = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            highlighted.Setters.Add(new Setter(Control.BackgroundProperty, WfThemeStyles.Brush(palette.Hover)));
            style.Triggers.Add(highlighted);

            // Недоступный пункт (в таблице пространств имён ячейки только для чтения) — приглушённый текст:
            // системный светло-серый на тёмной поверхности не читается.
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(Control.ForegroundProperty, WfThemeStyles.Brush(palette.ForegroundMuted)));
            style.Triggers.Add(disabled);

            WfThemeStyles.MarkThemed(style, palette);
            return style;
        }

        /// <summary>
        /// Стиль разделителя: hairline <c>Separator</c> высотой 1px. Системный <see cref="Separator"/>
        /// рисует светлую линию, которая на тёмной поверхности выглядит как зазор чужого шаблона.
        /// </summary>
        private static Style CreateSeparatorStyle(StudioThemeColors palette, SolidColorBrush lineBrush)
        {
            // Линия получает прямую кисть палитры (токен MenuSeparator), а не TemplateBinding на
            // Control.Background: локальный Background, который выставит WF или чужой шаблон, иначе
            // перекрашивает линию, и она перестаёт быть палитрой.
            FrameworkElementFactory line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(Border.BackgroundProperty, lineBrush);
            line.SetValue(FrameworkElement.HeightProperty, 1d);
            line.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 4, 0, 4));

            ControlTemplate template = new ControlTemplate(typeof(Separator)) { VisualTree = line };
            template.Seal();

            Style style = new Style(typeof(Separator));
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.BackgroundProperty, lineBrush));
            style.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty, true));

            WfThemeStyles.MarkThemed(style, palette);
            return style;
        }

        private static FrameworkElementFactory CreateColumn(GridUnitType type)
        {
            FrameworkElementFactory column = new FrameworkElementFactory(typeof(ColumnDefinition));
            column.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, type));
            return column;
        }

        private static FrameworkElementFactory CreatePresenter(string contentSource, int column)
        {
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, contentSource);
            presenter.SetValue(Grid.ColumnProperty, column);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            return presenter;
        }

        /// <summary>
        /// Шеврон справа у пункта-подкатегории. Видимость вычисляет <see cref="SubmenuArrowVisibilityConverter"/>
        /// по <see cref="MenuItem.Role"/> через привязку к <c>TemplatedParent</c>.
        /// </summary>
        private static FrameworkElementFactory CreateSubmenuArrow(StudioThemeColors palette)
        {
            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), SubmenuArrowPartName);
            arrow.SetValue(Grid.ColumnProperty, 3);
            arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(FrameworkElement.WidthProperty, SubmenuArrowWidth);
            arrow.SetValue(FrameworkElement.HeightProperty, SubmenuArrowHeight);
            arrow.SetBinding(
                UIElement.VisibilityProperty,
                new Binding
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                    Path = new PropertyPath(MenuItem.RoleProperty),
                    Converter = SubmenuArrowVisibilityConverter.Instance
                });
            arrow.SetValue(
                System.Windows.Shapes.Path.DataProperty,
                Geometry.Parse("M 0,0 L 5,3.5 L 0,7 Z"));
            arrow.SetValue(System.Windows.Shapes.Path.FillProperty, WfThemeStyles.Brush(palette.Foreground));
            return arrow;
        }


        private static ControlTemplate SealItemTemplate(FrameworkElementFactory border)
        {
            ControlTemplate template = new ControlTemplate(typeof(MenuItem)) { VisualTree = border };
            template.Seal();
            return template;
        }

        /// <summary>Шаблоны одной палитры: создаются один раз и дальше только переиспользуются.</summary>
        private sealed class MenuTheme
        {
            public MenuTheme(StudioThemeColors palette)
            {
                Palette = palette;
                MenuTemplate = CreateMenuTemplate(palette);
                ItemsPanel = CreateItemsPanel();
                ItemStyle = CreateItemStyle(palette);
                SeparatorLineBrush = WfThemeStyles.Brush(palette.MenuSeparator);
                SeparatorStyle = CreateSeparatorStyle(palette, SeparatorLineBrush);
                ItemSelector = new MenuContainerStyleSelector(ItemStyle, SeparatorStyle);
            }

            public StudioThemeColors Palette { get; }

            public ControlTemplate MenuTemplate { get; }

            public ItemsPanelTemplate ItemsPanel { get; }

            public Style ItemStyle { get; }

            public Style SeparatorStyle { get; }

            /// <summary>Кисть линии разделителя: токен <c>MenuSeparator</c> (эталон — светлее прочих hairline).</summary>
            public SolidColorBrush SeparatorLineBrush { get; }

            /// <summary>Стиль только для пунктов: <see cref="Separator"/> и прочие контейнеры не трогаются.</summary>
            public StyleSelector ItemSelector { get; }
        }

        /// <summary>
        /// Раздача стиля контейнерам меню. Нужен вместо <see cref="ItemsControl.ItemContainerStyle"/>:
        /// тот применяется к любому контейнеру, включая <see cref="Separator"/>, и падает на несовпадении
        /// <see cref="Style.TargetType"/>.
        /// </summary>
        private sealed class MenuContainerStyleSelector : StyleSelector
        {
            private readonly Style _itemStyle;

            private readonly Style _separatorStyle;

            public MenuContainerStyleSelector(Style itemStyle, Style separatorStyle)
            {
                _itemStyle = itemStyle;
                _separatorStyle = separatorStyle;
            }

            public override Style SelectStyle(object item, DependencyObject container)
            {
                if (item is MenuItem menuItem)
                {
                    // Рекурсивно: подменю MenuItem — тоже ItemsControl, и без явной передачи селектора
                    // вложенные пункты получают чужой стиль (MaterialDesign/Aero2).
                    menuItem.ItemContainerStyleSelector = this;
                    return _itemStyle;
                }

                // Разделитель: раньше возвращался null, и он оставался на чужом неявном стиле — линию
                // рисовал чужой делитель, а не палитра. Штатный Separator — свой контейнер, селектор
                // для него не спрашивают (стиль ставит ApplyChildren), но разделитель-данные в меню на
                // ItemsSource приходит именно сюда.
                if (item is Separator || container is Separator)
                {
                    return _separatorStyle;
                }

                return null;
            }
        }


        /// <summary>
        /// Роль пункта меню → видимость шеврона подменю. Виден только у пунктов с вложенным меню
        /// (<see cref="MenuItemRole.SubmenuHeader"/>, <see cref="MenuItemRole.TopLevelHeader"/>).
        /// </summary>
        private sealed class SubmenuArrowVisibilityConverter : IValueConverter
        {
            public static readonly SubmenuArrowVisibilityConverter Instance = new SubmenuArrowVisibilityConverter();

            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                return value is MenuItemRole role
                    && (role == MenuItemRole.SubmenuHeader || role == MenuItemRole.TopLevelHeader)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }

            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                throw new NotSupportedException();
            }
        }

        /// <summary>
        /// Реакция на изменение состава пунктов: WF наполняет меню в ответ на <c>Opened</c>, то есть уже
        /// после <see cref="Apply"/>. Добранные пункты и разделители получают стиль и кисть палитры.
        /// </summary>
        private sealed class ItemsHook
        {
            private readonly ItemsControl _owner;

            public ItemsHook(ItemsControl owner)
            {
                _owner = owner;
            }

            public void OnItemsChanged(object sender, ItemsChangedEventArgs e)
            {
                // Палитра берётся у владельца цепочки: контекстное меню дизайнера или верхняя полоса.
                StudioThemeColors palette = PaletteOfOwner(_owner);
                if (palette == null)
                {
                    return;
                }

                MenuTheme theme = ThemeFor(palette);
                // Полоса (Menu) шапки не перестилизует: их вид задан XAML-шаблонами по роли.
                ApplyChildren(_owner, theme, keepItemStyles: !(_owner is Menu));
                PaintSeparatorLines(_owner, theme);
            }
        }

        /// <summary>
        /// Палитра владельца панели пунктов: контекстное меню дизайнера или верхняя полоса
        /// (см. <see cref="ApplyBar"/>). <c>null</c> — панель ни тому, ни другому не принадлежит.
        /// </summary>
        private static StudioThemeColors PaletteOfOwner(DependencyObject element)
        {
            for (DependencyObject current = element; current != null; current = ParentOf(current))
            {
                if (current is Menu bar && BarApplied.TryGetValue(bar, out PaletteMark mark))
                {
                    return mark.Palette;
                }

                if (current is ContextMenu menu)
                {
                    StudioThemeColors palette = PaletteOf(menu);
                    if (palette != null)
                    {
                        return palette;
                    }
                }
            }

            return null;
        }

        /// <summary>Палитра, которой оформлено меню (смена темы пересобирает шаблоны).</summary>
        private sealed class PaletteMark
        {
            public StudioThemeColors Palette { get; set; }

            /// <summary>
            /// Палитру задал тот, кто создал меню (фабрика/перекраска сервиса): общий проход по меню
            /// дизайнера её не перебивает — иначе меню, созданное в другой палитре, перекрашивалось бы
            /// «палитрой окружения».
            /// </summary>
            public bool ExplicitPalette { get; set; }
        }
    }
}
