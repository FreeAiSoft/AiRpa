using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shell;
using RPA.Controls;

namespace RPA.Helpers
{
    /// <summary>
    /// Тема для окон WF, которые создаёт не студия: редактор выражений по кнопке «…» в окне «Свойства»
    /// открывается в окне WF (<c>WorkflowElementDialogWindow</c>/<c>EditorDialog</c>), а это обычный
    /// <see cref="Window"/> с системным заголовком — он белый в любой теме, и <see cref="WfDesignerTheme"/>
    /// до него не достаёт (окно не является потомком <c>DesignerView</c>).
    /// <para>
    /// Что делает <see cref="Apply"/> (идемпотентно и без исключений):
    /// <list type="number">
    /// <item>снимает системный caption — <c>WindowChrome.CaptionHeight = 0</c> (как у окон студии);</item>
    /// <item>красит окно ключами палитры через <c>SetResourceReference</c> (переживает смену темы);</item>
    /// <item>оборачивает содержимое в <see cref="Grid"/> с полосой заголовка
    /// <see cref="StudioTitleBar"/> (32 px) — иначе окно нечем перетащить и нечем закрыть;</item>
    /// <item>прибавляет высоту полосы к <c>Height</c>/<c>MinHeight</c>: WF ставит диалогу
    /// <c>Height = MinHeight</c>, и без прибавки содержимое сжимается, а окно меняет высоту;</item>
    /// <item>красит содержимое (<see cref="ThemeContent"/>): таблица аргументов, поля, кнопки — иначе
    /// плашки и состояния остаются от системной темы Aero2;</item>
    /// <item>включает скругление <see cref="WindowCorner"/> (DWM + region-fallback теперь работает,
    /// потому что chrome у окна появился).</item>
    /// </list>
    /// </para>
    /// </summary>
    public static class WfDialogWindowTheme
    {
        /// <summary>Высота полосы заголовка — как у главного окна и диалогов студии.</summary>
        public const double TitleBarHeight = 32d;

        /// <summary>Толщина кромки для изменения размера: системный grip исчезает вместе с caption.</summary>
        public const double ResizeBorderThickness = 6d;

        private static readonly ConditionalWeakTable<Window, object> Applied = new ConditionalWeakTable<Window, object>();

        /// <summary>Подписка класса на <see cref="FrameworkElement.LoadedEvent"/> (ставится один раз на процесс).</summary>
        private static bool _hooked;

        /// <summary>Общий проход по окнам WF подключён (диагностика и тесты).</summary>
        public static bool IsHooked => _hooked;

        /// <summary>
        /// Подключает общий проход по окнам WF: окна диалогов создаёт сам WF внутри
        /// <c>WorkflowElementDialog.Show</c> (<c>WorkflowElementDialogWindow</c>/<c>EditorDialog</c>), поэтому
        /// до показа ссылки на окно у студии нет. Раньше тему ставил только редактор выражений при своей
        /// загрузке, и окно аргументов (<c>DynamicArgumentDialog</c>) оставалось с системным заголовком,
        /// пока в нём не появлялся <c>ExpressionTextBox</c> — то есть до первого клика по «Create Argument».
        /// <para>
        /// Обработчик класса ловит <see cref="FrameworkElement.LoadedEvent"/> любого <see cref="Window"/>
        /// и применяет тему только к окнам WF (<see cref="IsWfDialog"/>). Идемпотентно: старт приложения и
        /// каждая смена темы вызывают один и тот же метод.
        /// </para>
        /// </summary>
        public static void Hook()
        {
            if (_hooked)
            {
                return;
            }

            _hooked = true;
            EventManager.RegisterClassHandler(
                typeof(Window),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler(OnWindowLoaded),
                handledEventsToo: true);
        }

        private static void OnWindowLoaded(object sender, RoutedEventArgs args)
        {
            if (sender is Window window && IsWfDialog(window))
            {
                _ = Apply(window);
            }
        }

        /// <summary>
        /// Применяет тему студии к окну WF. Возвращает <c>true</c>, если окно было изменено этим вызовом
        /// (повторный вызов для того же окна — <c>false</c>). Исключения не выходят наружу: окно должно
        /// открыться в любом случае.
        /// </summary>
        public static bool Apply(Window window)
        {
            return Apply(window, StudioPalette.Active);
        }

        /// <summary>
        /// Применяет тему студии к окну WF с явной палитрой. Возвращает <c>true</c>, если окно было
        /// изменено этим вызовом (повторный вызов для того же окна — <c>false</c>). Исключения не выходят
        /// наружу: окно должно открыться в любом случае.
        /// </summary>
        public static bool Apply(Window window, StudioThemeColors palette)
        {
            if (window == null)
            {
                return false;
            }

            lock (Applied)
            {
                if (Applied.TryGetValue(window, out _))
                {
                    return false;
                }

                Applied.Add(window, new object());
            }

            try
            {
                ApplyWindowChrome(window);
                ApplyPalette(window);
                WrapContent(window);
                CompensateForTitleBar(window);
                ThemeContent(window.Content as DependencyObject, palette ?? StudioPalette.Active);
                _ = WindowCorner.Enable(window);
                return true;
            }
            catch (Exception ex)
            {
                // Тема декоративная: диалог важнее темы.
                System.Diagnostics.Debug.WriteLine($"WfDialogWindowTheme.Apply ERROR: {ex}");
                return false;
            }
        }

        /// <summary>Тема уже применена хелпером (для диагностики и тестов).</summary>
        public static bool IsApplied(Window window)
        {
            if (window == null)
            {
                return false;
            }

            lock (Applied)
            {
                return Applied.TryGetValue(window, out _);
            }
        }

        /// <summary>
        /// Является ли окно диалогом WF (редактор выражений, редактор аргумента и т.п.).
        /// Проверка по типам, а не по ссылке на сборку WF: типы <c>EditorDialog</c> внутренние.
        /// </summary>
        public static bool IsWfDialog(Window window)
        {
            if (window == null)
            {
                return false;
            }

            Type type = window.GetType();
            if (!string.Equals(type.Namespace, "System.Activities.Presentation", StringComparison.Ordinal)
                && !string.Equals(type.Namespace, "System.Activities.Presentation.View", StringComparison.Ordinal))
            {
                // Окна студии (RPA.*) — не наш случай: они уже на теме студии.
                return false;
            }

            return string.Equals(type.Name, "WorkflowElementDialogWindow", StringComparison.Ordinal)
                   || string.Equals(type.Name, "EditorDialog", StringComparison.Ordinal)
                   || string.Equals(type.BaseType?.Name, "WorkflowElementDialog", StringComparison.Ordinal);
        }

        /// <summary>
        /// Компенсирует высоту окна под добавленную полосу заголовка: WF жёстко ставит диалогу
        /// <c>Height = MinHeight</c> (у окна аргументов — 200), и без прибавки содержимое сжимается
        /// ровно на высоту полосы, а окно «прыгает» при первом же клике.
        /// </summary>
        private static void CompensateForTitleBar(Window window)
        {
            if (!double.IsNaN(window.Height) && window.Height > 0)
            {
                window.Height += TitleBarHeight;
            }

            if (!double.IsNaN(window.MinHeight) && window.MinHeight > 0)
            {
                window.MinHeight += TitleBarHeight;
            }

            if (!double.IsNaN(window.MaxHeight) && !double.IsInfinity(window.MaxHeight))
            {
                window.MaxHeight += TitleBarHeight;
            }
        }

        /// <summary>
        /// Тема содержимого WF-диалога. Одного окна мало: <c>DynamicArgumentDesigner</c> собирается из
        /// системной темы Aero2 (плита кнопки <c>#FFDDDDDD</c>, синяя рамка таблицы, светло-жёлтые
        /// состояния наведения <c>#FFE8A6</c>), а <c>WorkflowElementDialogWindow</c> красит только свой
        /// фон. Проходы идут в том же порядке, что и в дизайнере: сначала гашение светлых кистей
        /// шаблонов, затем общий темизатор контролов, таблица (она красит и панель-контейнер) и кнопки.
        /// Идемпотентно: повторный вызов только перекрашивает.
        /// </summary>
        internal static void ThemeContent(DependencyObject content, StudioThemeColors palette)
        {
            if (content == null || palette == null)
            {
                return;
            }

            // Неявные стили MaterialDesign из App.xaml перебивают нативную форму WF-контролов —
            // в окне диалога кладутся те же заглушки, что и в дизайнере.
            if (content is FrameworkElement element)
            {
                WfActivityTheme.UseNativeControlStyles(element.Resources, palette);
            }

            WfThemeStyles.NeutralizeLightBrushes(content, palette);
            WfVisualTreeThemer.Apply(content, palette);
            WfDataGridTheme.Apply(content, palette);
            ThemeButtons(content, palette);
        }

        /// <summary>
        /// На сколько пикселей кнопки диалога выше кнопок системной темы (поровну сверху и снизу).
        /// </summary>
        internal const double DialogButtonHeightDelta = 2d;

        /// <summary>
        /// На сколько пикселей текст кнопки диалога опускается ниже геометрического центра.
        /// <para>
        /// Замер рендером кнопки в битмап (кнопка 21 px, Roboto 12): чернила глифов занимают строки 5..13,
        /// то есть зазор сверху 5 px, снизу 7 px — «по коробке» текст стоит ровно, а выглядит прижатым
        /// кверху, потому что рамка строки включает выносные элементы шрифта, которых у прописных нет.
        /// Сдвиг на 1 px даёт равные зазоры 6/6. Высота кнопки от сдвига не меняется: пиксель прибавляется
        /// к верхнему отступу и убирается из нижнего.
        /// </para>
        /// </summary>
        internal const double DialogButtonTextOffsetY = 1d;

        /// <summary>Имя <c>Border</c> в шаблоне кнопки диалога (для тестов и диагностики).</summary>
        internal const string DialogButtonBorderName = "StudioDialogButtonBorder";

        /// <summary>Кнопки, которым уже поставлен наш шаблон и прибавка высоты (один раз на кнопку).</summary>
        private static readonly ConditionalWeakTable<Button, object> ShapedButtons =
            new ConditionalWeakTable<Button, object>();

        /// <summary>Шаблон кнопки диалога: создаётся один раз, от палитры не зависит (цвета — привязками).</summary>
        private static ControlTemplate _dialogButtonTemplate;

        /// <summary>
        /// Кнопки диалога (OK/Cancel). Плиту и состояния рисуют триггеры шаблона системной темы мимо
        /// <c>TemplateBinding</c>, поэтому цвета ставятся локальными значениями по подписке на состояние.
        /// Форму триггерами не задать (системный шаблон рисует прямые углы), поэтому кнопке ставится свой
        /// шаблон — см. <see cref="ApplyButtonShape"/>.
        /// </summary>
        private static void ThemeButtons(DependencyObject content, StudioThemeColors palette)
        {
            foreach (Button button in Descendants<Button>(content))
            {
                ApplyButtonShape(button);

                WfThemeStyles.WatchState(
                    button,
                    palette,
                    ApplyButtonColors,
                    UIElement.IsMouseOverProperty,
                    ButtonBase.IsPressedProperty,
                    UIElement.IsEnabledProperty);
            }
        }

        /// <summary>
        /// Форма кнопки диалога: скруглённые углы (радиус из палитры, как у кнопок студии) и высота +2 px.
        /// <para>
        /// Почему свой шаблон, а не правка системного: кнопка WF рисуется системной темой Aero2, её шаблон
        /// даёт <c>Border</c> с <c>CornerRadius = 0</c> и хромировку триггерами мимо <c>TemplateBinding</c>
        /// (замерено на живом окне: корень визуального дерева — <c>Border</c>, <c>CornerRadius = 0,0,0,0</c>,
        /// <c>BorderThickness = 1,1,1,1</c>, <c>Padding = 1,1,1,1</c>, естественная высота 18,4 px при Roboto
        /// 12 pt). Свой шаблон даёт одинаковую форму в любой системной теме, а цвета приходят привязками к
        /// свойствам кнопки, которые ставит <see cref="ApplyButtonColors"/>.
        /// </para>
        /// <para>
        /// Прибавка высоты идёт через <c>Padding</c> (по пикселю сверху и снизу): шаблон отдаёт его
        /// <c>Border</c>, поэтому величина не зашита в шаблон, а отсчитывается от фактического отступа темы.
        /// </para>
        /// </summary>
        private static void ApplyButtonShape(Button button)
        {
            if (button == null || ShapedButtons.TryGetValue(button, out _))
            {
                return;
            }

            ShapedButtons.Add(button, new object());
            button.Template = DialogButtonTemplate;

            // Текст по центру по вертикали (дефолт Control — Top) и на пиксель ниже центра: так чернила
            // глифов встают ровно между кромками (см. DialogButtonTextOffsetY).
            button.VerticalContentAlignment = VerticalAlignment.Center;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;

            Thickness padding = button.Padding;
            double half = DialogButtonHeightDelta / 2d;
            button.Padding = new Thickness(
                padding.Left,
                padding.Top + half + DialogButtonTextOffsetY,
                padding.Right,
                padding.Bottom + half - DialogButtonTextOffsetY);
        }

        /// <summary>
        /// Шаблон кнопки диалога: скруглённый <c>Border</c> с содержимым по центру. Цвета, рамка и отступы
        /// берутся у самой кнопки (<c>Background</c>, <c>BorderBrush</c>, <c>Padding</c>), поэтому и смена
        /// темы, и состояния (наведение/нажатие/недоступность) перекрашивают кнопку без пересоздания шаблона.
        /// </summary>
        internal static ControlTemplate DialogButtonTemplate
        {
            get
            {
                if (_dialogButtonTemplate != null)
                {
                    return _dialogButtonTemplate;
                }

                FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border), DialogButtonBorderName);
                border.SetValue(Border.CornerRadiusProperty, new CornerRadius(StudioPalette.ButtonCornerRadius));
                border.SetValue(Border.BorderThicknessProperty, new Thickness(1d));
                border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
                border.SetBinding(Border.BackgroundProperty, TemplatedParentBinding("Background"));
                border.SetBinding(Border.BorderBrushProperty, TemplatedParentBinding("BorderBrush"));
                border.SetBinding(Border.PaddingProperty, TemplatedParentBinding("Padding"));

                FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
                presenter.SetBinding(ContentPresenter.ContentProperty, TemplatedParentBinding("Content"));
                presenter.SetBinding(ContentPresenter.ContentTemplateProperty, TemplatedParentBinding("ContentTemplate"));
                presenter.SetBinding(
                    FrameworkElement.HorizontalAlignmentProperty,
                    TemplatedParentBinding("HorizontalContentAlignment"));
                presenter.SetBinding(
                    FrameworkElement.VerticalAlignmentProperty,
                    TemplatedParentBinding("VerticalContentAlignment"));
                border.AppendChild(presenter);

                ControlTemplate template = new ControlTemplate(typeof(ButtonBase)) { VisualTree = border };
                template.Seal();
                _dialogButtonTemplate = template;
                return _dialogButtonTemplate;
            }
        }

        private static Binding TemplatedParentBinding(string path)
        {
            return new Binding(path) { RelativeSource = RelativeSource.TemplatedParent, Mode = BindingMode.OneWay };
        }

        private static void ApplyButtonColors(DependencyObject element, StudioThemeColors colors)
        {
            if (!(element is Button button))
            {
                return;
            }

            SolidColorBrush fill = WfThemeStyles.Brush(
                button.IsPressed ? colors.Selected
                : button.IsMouseOver ? colors.Hover
                : colors.SurfaceAlt);
            SolidColorBrush line = WfThemeStyles.Brush(colors.SeparatorStrong);
            SolidColorBrush text = WfThemeStyles.Brush(button.IsEnabled ? colors.Foreground : colors.ForegroundMuted);

            button.Background = fill;
            button.BorderBrush = line;
            button.Foreground = text;
            button.FontFamily = WfThemeStyles.Font;

            // Внутренний Border шаблона красится привязками к этим свойствам (см. DialogButtonTemplate):
            // локальные значения на нём не нужны и разрывали бы привязку.
        }

        private static DependencyObject ParentOf(DependencyObject element)
        {
            if (element is Visual)
            {
                DependencyObject visualParent = VisualTreeHelper.GetParent(element);
                if (visualParent != null)
                {
                    return visualParent;
                }
            }

            return LogicalTreeHelper.GetParent(element);
        }

        /// <summary>
        /// Обход поддерева по логическим и визуальным детям: до отрисовки дерево только логическое
        /// (<c>WfDataGridTheme.FindTables</c> устроен так же). Внутрь полосы заголовка студии не заходим —
        /// её кнопки уже на теме студии явным стилем.
        /// </summary>
        private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null)
            {
                yield break;
            }

            HashSet<DependencyObject> seen = new HashSet<DependencyObject>();
            Stack<DependencyObject> pending = new Stack<DependencyObject>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                DependencyObject current = pending.Pop();
                if (!seen.Add(current))
                {
                    continue;
                }

                if (current is T match)
                {
                    yield return match;
                }

                if (current is StudioTitleBar)
                {
                    continue;
                }

                foreach (DependencyObject child in XamlHelper.Children(current))
                {
                    pending.Push(child);
                }
            }
        }

        /// <summary>
        /// Значение <c>WindowChrome.GlassFrameThickness</c>, при котором у окна остаётся системная тень DWM.
        /// <para>
        /// Замерено пробником на живом окне WF-диалога (Windows 10 21H2): при <c>Thickness(0)</c>
        /// <c>DwmGetWindowAttribute(DWMWA_NCRENDERING_ENABLED)</c> возвращает <c>0</c>, extended frame
        /// совпадает с <c>GetWindowRect</c> и снаружи окна ровный фон — тени нет. При <c>(0,0,0,1)</c>
        /// NC rendering включён (<c>1</c>), снаружи видно затухание <c>0x64 → 0x80</c> на ~24 px.
        /// </para>
        /// <para>
        /// Почему не «своя» тень: <c>DropShadowEffect</c> требует внешнего отступа, а WPF обрезает всё по
        /// границе окна, поэтому без <c>AllowsTransparency</c> своя тень невозможна, а
        /// <c>AllowsTransparency</c> нельзя выставить после показа окна (WF создаёт окно внутри
        /// <c>WorkflowElementDialog.Show</c>, хук получает его уже показанным по <c>Loaded</c>).
        /// </para>
        /// <para>
        /// Плата: при ненулевом glass WPF не включает region-скругление (<c>SetWindowRgn</c>), поэтому на
        /// Windows 10 окно WF-диалога остаётся прямоугольным (на Windows 11 скругление даёт DWM независимо
        /// от этого значения). У окон студии (<c>GlassFrameThickness="0"</c> в их XAML) тени по-прежнему
        /// нет — это осознанное отличие диалогов WF.
        /// </para>
        /// </summary>
        internal static readonly Thickness ShadowGlassFrame = new Thickness(0, 0, 0, 1);

        private static void ApplyWindowChrome(Window window)
        {
            if (WindowChrome.GetWindowChrome(window) is WindowChrome existing)
            {
                // У окна уже есть chrome (диалог WF мог создать свой) — правим caption и glass.
                existing.CaptionHeight = 0;
                existing.GlassFrameThickness = ShadowGlassFrame;
                return;
            }

            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(ResizeBorderThickness),
                GlassFrameThickness = ShadowGlassFrame,
                CornerRadius = new CornerRadius(StudioPalette.WindowCornerRadius),
                UseAeroCaptionButtons = false
            });
        }

        private static void ApplyPalette(Window window)
        {
            // DynamicResource вместо прямых кистей: смена темы на лету не оставит окно светлым.
            window.SetResourceReference(Control.BackgroundProperty, StudioBrushes.SurfaceKey);
            window.SetResourceReference(Control.ForegroundProperty, StudioBrushes.ForegroundKey);
            window.SetResourceReference(Control.FontFamilyProperty, StudioFonts.FontFamilyKey);
        }

        private static void WrapContent(Window window)
        {
            if (window.Content is StudioTitleBar)
            {
                // Окно уже обёрнуто (например, Apply позвали дважды с разных точек).
                return;
            }

            object content = window.Content;

            // Отцепляем прежнее содержимое: элемент не может быть ребёнком двух родителей,
            // а WF-диалог держит своё содержимое именно в Content окна.
            window.Content = null;

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TitleBarHeight) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StudioTitleBar titleBar = new StudioTitleBar();
            Grid.SetRow(titleBar, 0);
            _ = root.Children.Add(titleBar);

            if (content is UIElement element)
            {
                Grid.SetRow(element, 1);
                _ = root.Children.Add(element);
            }
            else if (content != null)
            {
                ContentControl host = new ContentControl { Content = content };
                Grid.SetRow(host, 1);
                _ = root.Children.Add(host);
            }

            window.Content = root;
        }
    }
}
