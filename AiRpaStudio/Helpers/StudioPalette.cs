using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Agent.Core.Models;
using RPA.Shared.Models;

namespace RPA.Helpers
{
    /// <summary>
    /// Единая палитра студии в стиле Visual Studio 2026 (правила и токены — docs\Vs2026_Theme_Plan.md, §1-§2).
    /// <para>
    /// Что гарантирует палитра:
    /// один фон (<see cref="StudioThemeColors.Surface"/>) для окна, панелей, заголовков, вкладок, контента
    /// документов и поверхности дизайнера; различие зон передаётся только hairline-разделителем и яркостью
    /// (SurfaceAlt → Hover → TabActive → Selected); акцентных цветов нет — единственное исключение красный hover кнопки
    /// закрытия; ровно две палитры (тёмная и светлая), третьей «смешанной» нет.
    /// Исключение из «одного фона» — док-панели AvalonDock и шапка главного окна: в макет2 у них
    /// собственные полосы (см. <see cref="StudioPalette.DockTokenNames"/> и <see cref="StudioPalette.ChromeTokenNames"/>).
    /// </para>
    /// <para>
    /// Кисти из этих значений создаются только кодом (см. <see cref="StudioBrushes"/> и
    /// <see cref="DockingThemeBrushes"/>): объявлять алиасы в XAML через
    /// <c>&lt;DynamicResource x:Key="..." ResourceKey="..."/&gt;</c> запрещено — в словарь попадает
    /// <c>ResourceReferenceExpression</c> и WPF падает с <c>XamlParseException</c> на сеттерах стилей.
    /// </para>
    /// </summary>
    public static class StudioPalette
    {
        // Имена токенов (см. таблицу §2 плана).
        public const string SurfaceToken = "Surface";
        public const string SurfaceAltToken = "SurfaceAlt";
        public const string HoverToken = "Hover";
        public const string SelectedToken = "Selected";

        /// <summary>
        /// Фон выбранной (активной) вкладки. Отдельный токен: активная вкладка обязана быть светлее
        /// неактивной (<see cref="StudioThemeColors.SurfaceAlt"/>), но не сливаться с фоном контента.
        /// </summary>
        public const string TabActiveToken = "TabActive";
        public const string SeparatorToken = "Separator";
        public const string SeparatorStrongToken = "SeparatorStrong";

        /// <summary>
        /// Линия-разделитель внутри меню. Отдельный токен, потому что в эталоне (<c>Безымянный2.png</c>)
        /// линия меню заметно светлее обычного hairline между зонами: <c>#757575</c> против
        /// <c>Separator</c> = <c>#373737</c>. До этого токена линию рисовал чужой шаблон (делитель
        /// MaterialDesign ровно того же цвета), поэтому цвет не был виден в палитре.
        /// </summary>
        public const string MenuSeparatorToken = "MenuSeparator";
        public const string ForegroundToken = "Foreground";
        public const string ForegroundMutedToken = "ForegroundMuted";
        public const string CloseHoverBackgroundToken = "CloseHoverBackground";
        public const string CloseHoverForegroundToken = "CloseHoverForeground";
        public const string OverlayFillToken = "OverlayFill";
        public const string OverlayStrokeToken = "OverlayStroke";

        // --- Токены шапки главного окна (макет2.jpg, снято попиксельно). ---
        // Шапка не производна от Surface: в макете это три отдельные полосы со своими уровнями
        // яркости: блок кнопок совпадает с плитой панели (#1B1C21), полоса заголовка (#202020) и строка
        // меню (#1F2229) светлее, а темнее всего — подложка под панелями (Dock.Backdrop #141519).
        /// <summary>Фон полосы заголовка главного окна (макет2: #202020).</summary>
        public const string TitleBarStripToken = "TitleBarStrip";

        /// <summary>Фон строки меню (макет2: #1F2229 — холодный серый, чуть светлее заголовка).</summary>
        public const string MenuStripToken = "MenuStrip";

        /// <summary>Фон блока кнопок под меню (макет2: #1B1C21 — самая тёмная полоса шапки).</summary>
        public const string ToolbarStripToken = "ToolbarStrip";

        // --- Токены док-панелей AvalonDock (макет2.jpg, снято попиксельно). ---
        // В макете панель — скруглённая плита на более тёмной подложке: у неё своя полоса заголовка,
        // своя полоса вкладок и своя активная вкладка (единственный холодный «не серый» фон). Плита
        // панели совпадает с Surface (#1B1C21), поэтому отдельного токена плиты нет.
        /// <summary>Подложка под панелями: зазоры между панелями и поле вокруг них (макет2: #141519).</summary>
        public const string DockBackdropToken = "Dock.Backdrop";

        /// <summary>Полоса заголовка панели (макет2: #272A33 — светлее плиты панели).</summary>
        public const string DockPanelHeaderToken = "Dock.PanelHeader";

        /// <summary>Полоса вкладок панели (макет2: #191C22 — темнее плиты панели).</summary>
        public const string DockTabStripToken = "Dock.TabStrip";

        /// <summary>Активная вкладка панели (макет2: #383E4C — холодная пилюля на полосе вкладок).</summary>
        public const string DockTabActiveToken = "Dock.TabActive";

        // --- Токены заглушки пустой панели документов (клеточка по макет2.jpg, см.
        // AiRpaStudio\Docs\Designer_EmptyState_Plan.md, §1). Полотно заглушки — самая тёмная
        // поверхность палитры (совпадает с подложкой под панелями), линии клеточки — на несколько
        // единиц ярче полотна: сетка обязана читаться, но не спорить с содержимым панели.
        /// <summary>Полотно сетки пустого дизайнера (макет2: #141519).</summary>
        public const string EmptyDesignerCanvasToken = "EmptyDesignerCanvas";

        /// <summary>Линия сетки пустого дизайнера (макет2: #26272E — пик линии 37-40 на фоне 19-20).</summary>
        public const string EmptyDesignerGridLineToken = "EmptyDesignerGridLine";

        /// <summary>Все токены, которые обязана содержать каждая палитра.</summary>
        public static readonly IReadOnlyList<string> TokenNames = new[]
        {
            SurfaceToken,
            SurfaceAltToken,
            HoverToken,
            SelectedToken,
            TabActiveToken,
            SeparatorToken,
            SeparatorStrongToken,
            MenuSeparatorToken,
            ForegroundToken,
            ForegroundMutedToken,
            CloseHoverBackgroundToken,
            CloseHoverForegroundToken,
            OverlayFillToken,
            OverlayStrokeToken,
            TitleBarStripToken,
            MenuStripToken,
            ToolbarStripToken,
            DockBackdropToken,
            DockPanelHeaderToken,
            DockTabStripToken,
            DockTabActiveToken,
            EmptyDesignerCanvasToken,
            EmptyDesignerGridLineToken
        };

        /// <summary>
        /// Токены шапки главного окна (полоса заголовка, строка меню, блок кнопок). В макете у них
        /// собственные значения, не производные от <see cref="StudioThemeColors.Surface"/>, и
        /// допускается лёгкий холодный сдвиг (≤ 12): полоса меню — #1F2229 (chroma 10), это chrome
        /// «как в Visual Studio», а не акцент. В проходы перекраски WF-контролов не входят.
        /// </summary>
        public static readonly IReadOnlyList<string> ChromeTokenNames = new[]
        {
            TitleBarStripToken,
            MenuStripToken,
            ToolbarStripToken
        };

        /// <summary>
        /// Токены фона и состояний: строго монохромные (max(R,G,B) - min(R,G,B) ≤ 6)
        /// и различаются только яркостью — это и есть механизм передачи состояния без акцента.
        /// </summary>
        public static readonly IReadOnlyList<string> NeutralTokenNames = new[]
        {
            SurfaceToken,
            SurfaceAltToken,
            HoverToken,
            SelectedToken,
            TabActiveToken,
            SeparatorToken,
            EmptyDesignerCanvasToken
        };

        /// <summary>
        /// Токены текста и границ: допускается лёгкий холодный сдвиг (≤ 12), потому что «чистый» серый
        /// на мелком тексте читается хуже.
        /// </summary>
        public static readonly IReadOnlyList<string> TextTokenNames = new[]
        {
            ForegroundToken,
            ForegroundMutedToken,
            SeparatorStrongToken,
            EmptyDesignerGridLineToken
        };

        // Скругления (правило 3 раздела §1 плана).
        public const double WindowCornerRadius = 8d;
        public const double TabCornerRadius = 4d;
        public const double ButtonCornerRadius = 4d;
        public const double MenuCornerRadius = 6d;

        // Скругление и зазоры док-панелей (макет2.jpg): угол панели ≈4 px снимка ≈ 3 DIP, зазор
        // между панелями ≈8 px ≈ 6 DIP (его даёт невидимый ресайзер той же ширины). Поле от края
        // окна (≈5 px снимка) отдельного токена не требует: его дают пустые полосы автоскрытия.
        public const double PanelCornerRadius = 3d;
        public const double DockGap = 6d;

        // Геометрия сетки заглушки пустого дизайнера (клеточка по макет2.jpg, §1 и §4.1 плана
        // AiRpaStudio\Docs\Designer_EmptyState_Plan.md): шаг снят как 45.6 DIP, взято ровное 46
        // (расхождение 0.9 %); линия — 1 DIP, потому что в макете она тоже мягкая, не «алиасная».
        public const double EmptyDesignerGridCell = 46d;
        public const double EmptyDesignerGridThickness = 1d;

        /// <summary>
        /// Токены док-панелей. В макет2 у них собственные значения, не производные от
        /// <see cref="StudioThemeColors.Surface"/>: полоса заголовка светлее плиты панели,
        /// полоса вкладок темнее, а активная вкладка — холодная пилюля (chroma ≈ 20, единственный
        /// «цветной» фон палитры кроме кнопки закрытия: так снято с макета).
        /// </summary>
        public static readonly IReadOnlyList<string> DockTokenNames = new[]
        {
            DockBackdropToken,
            DockPanelHeaderToken,
            DockTabStripToken,
            DockTabActiveToken
        };

        /// <summary>Прозрачность заливки оверлея перетаскивания: Surface @15%.</summary>
        public const byte OverlayFillAlpha = 0x26;

        /// <summary>Тёмная палитра (тема по умолчанию).</summary>
        public static StudioThemeColors Dark { get; } = new StudioThemeColors(
            theme: StudioTheme.Dark,
            surface: Rgb(0x1B, 0x1C, 0x21),
            surfaceAlt: Rgb(0x2E, 0x2E, 0x2F),
            hover: Rgb(0x33, 0x36, 0x38),
            selected: Rgb(0x40, 0x40, 0x46),
            tabActive: Rgb(0x3A, 0x3B, 0x3E),
            separator: Rgb(0x37, 0x37, 0x37),
            separatorStrong: Rgb(0x48, 0x48, 0x4F),
            menuSeparator: Rgb(0x75, 0x75, 0x75),
            foreground: Rgb(0xF1, 0xF1, 0xF1),
            foregroundMuted: Rgb(0x9D, 0xA0, 0xA6),
            closeHoverBackground: Rgb(0xE8, 0x11, 0x23),
            closeHoverForeground: Rgb(0xFF, 0xFF, 0xFF),
            titleBarStrip: Rgb(0x20, 0x20, 0x20),
            menuStrip: Rgb(0x1F, 0x22, 0x29),
            toolbarStrip: Rgb(0x1B, 0x1C, 0x21),
            dockBackdrop: Rgb(0x14, 0x15, 0x19),
            dockPanelHeader: Rgb(0x27, 0x2A, 0x33),
            dockTabStrip: Rgb(0x19, 0x1C, 0x22),
            dockTabActive: Rgb(0x38, 0x3E, 0x4C),
            emptyDesignerCanvas: Rgb(0x14, 0x15, 0x19),
            emptyDesignerGridLine: Rgb(0x26, 0x27, 0x2E));

        /// <summary>Светлая палитра.</summary>
        public static StudioThemeColors Light { get; } = new StudioThemeColors(
            theme: StudioTheme.Light,
            surface: Rgb(0xFF, 0xFF, 0xFF),
            surfaceAlt: Rgb(0xF3, 0xF3, 0xF3),
            hover: Rgb(0xEA, 0xEA, 0xEA),
            selected: Rgb(0xE4, 0xE4, 0xE4),
            tabActive: Rgb(0xFF, 0xFF, 0xFF),
            separator: Rgb(0xE4, 0xE4, 0xE4),
            separatorStrong: Rgb(0xCF, 0xCF, 0xCF),
            menuSeparator: Rgb(0xE0, 0xE0, 0xE0),
            foreground: Rgb(0x1F, 0x1F, 0x1F),
            foregroundMuted: Rgb(0x5F, 0x63, 0x68),
            closeHoverBackground: Rgb(0xE8, 0x11, 0x23),
            closeHoverForeground: Rgb(0xFF, 0xFF, 0xFF),
            titleBarStrip: Rgb(0xF7, 0xF7, 0xF7),
            menuStrip: Rgb(0xFA, 0xFA, 0xFA),
            toolbarStrip: Rgb(0xF0, 0xF0, 0xF0),
            dockBackdrop: Rgb(0xED, 0xED, 0xED),
            dockPanelHeader: Rgb(0xF7, 0xF7, 0xF7),
            dockTabStrip: Rgb(0xF0, 0xF0, 0xF0),
            dockTabActive: Rgb(0xE4, 0xE4, 0xE4),
            emptyDesignerCanvas: Rgb(0xED, 0xED, 0xED),
            emptyDesignerGridLine: Rgb(0xDC, 0xDD, 0xE0));

        /// <summary>
        /// Активная тема студии — единственная точка правды по теме, к ней привязаны все подсистемы.
        /// <para>
        /// Ставится только из <c>AppSettings.ApplyTheme</c> (там же пересобирается палитра), до первой
        /// смены — <see cref="StudioTheme.Dark"/>: в тёмной теме стартуют и <c>App.xaml</c>, и чат.
        /// Никакая подсистема больше не «угадывает» тему по яркости кисти MaterialDesign: расхождение
        /// означало бы, что кто-то читает не этот источник.
        /// </para>
        /// </summary>
        public static StudioTheme Current { get; private set; } = StudioTheme.Dark;

        /// <summary>Палитра активной темы — то, чем красится студия при старте и после смены темы.</summary>
        public static StudioThemeColors Active => For(Current);

        /// <summary>Палитра по теме.</summary>
        public static StudioThemeColors For(StudioTheme theme)
        {
            return theme == StudioTheme.Light ? Light : Dark;
        }

        /// <summary>Запоминает активную тему. Единственная точка вызова — <c>AppSettings.ApplyTheme</c>.</summary>
        internal static void ApplyCurrent(StudioTheme theme)
        {
            Current = theme;
        }

        /// <summary>
        /// Тема по яркости фона в словаре ресурсов. Нужна только для чужого словаря (изолированные
        /// ресурсы плавающих окон, отдельный STA-поток окна ошибки) и для проверок распознавания —
        /// рабочие проходы студии берут <see cref="Current"/>.
        /// </summary>
        public static StudioTheme DetectTheme(ResourceDictionary resources)
        {
            return DetectDark(resources) ? StudioTheme.Dark : StudioTheme.Light;
        }

        /// <summary>
        /// Определяет тему по яркости фона в словаре ресурсов. Если фон найти не удалось,
        /// считаем тему тёмной: студия стартует в dark (M-04 плана).
        /// </summary>
        public static bool DetectDark(ResourceDictionary resources)
        {
            if (resources != null)
            {
                foreach (string key in BackgroundKeys)
                {
                    if (TryGetColor(resources, key, out Color background))
                    {
                        return Luminance(background) < 0.5;
                    }
                }
            }

            return true;
        }

        private static readonly string[] BackgroundKeys =
        {
            "MaterialDesign.Brush.Background",
            "MaterialDesign.Brush.Card.Background",
            "MaterialDesign.Brush.ToolBar.Background"
        };

        /// <summary>Воспринимаемая яркость 0..1.</summary>
        public static double Luminance(Color color)
        {
            return ((0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B)) / 255d;
        }

        /// <summary>Монохромность: разница между максимальным и минимальным каналом.</summary>
        public static int Chroma(Color color)
        {
            int max = Math.Max(color.R, Math.Max(color.G, color.B));
            int min = Math.Min(color.R, Math.Min(color.G, color.B));
            return max - min;
        }

        /// <summary>Тот же цвет с другой альфой (используется для заливки оверлея).</summary>
        public static Color WithAlpha(Color color, byte alpha)
        {
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }

        /// <summary>Читает цвет из кисти словаря, не разворачивая отложенные ссылки.</summary>
        public static bool TryGetColor(ResourceDictionary resources, string key, out Color color)
        {
            color = default;
            if (resources == null || key == null || !resources.Contains(key))
            {
                return false;
            }

            if (resources[key] is SolidColorBrush brush)
            {
                color = brush.Color;
                return true;
            }

            return false;
        }

        private static Color Rgb(byte r, byte g, byte b)
        {
            return Color.FromRgb(r, g, b);
        }
    }

    /// <summary>Набор токенов одной темы (тёмной или светлой).</summary>
    public sealed class StudioThemeColors
    {
        private readonly Dictionary<string, Color> _tokens;

        internal StudioThemeColors(
            StudioTheme theme,
            Color surface,
            Color surfaceAlt,
            Color hover,
            Color selected,
            Color tabActive,
            Color separator,
            Color separatorStrong,
            Color menuSeparator,
            Color foreground,
            Color foregroundMuted,
            Color closeHoverBackground,
            Color closeHoverForeground,
            Color titleBarStrip,
            Color menuStrip,
            Color toolbarStrip,
            Color dockBackdrop,
            Color dockPanelHeader,
            Color dockTabStrip,
            Color dockTabActive,
            Color emptyDesignerCanvas,
            Color emptyDesignerGridLine)
        {
            Theme = theme;
            _tokens = new Dictionary<string, Color>(StringComparer.Ordinal)
            {
                [StudioPalette.SurfaceToken] = surface,
                [StudioPalette.SurfaceAltToken] = surfaceAlt,
                [StudioPalette.HoverToken] = hover,
                [StudioPalette.SelectedToken] = selected,
                [StudioPalette.TabActiveToken] = tabActive,
                [StudioPalette.SeparatorToken] = separator,
                [StudioPalette.SeparatorStrongToken] = separatorStrong,
                [StudioPalette.MenuSeparatorToken] = menuSeparator,
                [StudioPalette.ForegroundToken] = foreground,
                [StudioPalette.ForegroundMutedToken] = foregroundMuted,
                [StudioPalette.CloseHoverBackgroundToken] = closeHoverBackground,
                [StudioPalette.CloseHoverForegroundToken] = closeHoverForeground,
                // Заливка оверлея перетаскивания — тот же Surface с прозрачностью 15%.
                [StudioPalette.OverlayFillToken] = StudioPalette.WithAlpha(surface, StudioPalette.OverlayFillAlpha),
                [StudioPalette.OverlayStrokeToken] = separatorStrong,
                [StudioPalette.TitleBarStripToken] = titleBarStrip,
                [StudioPalette.MenuStripToken] = menuStrip,
                [StudioPalette.ToolbarStripToken] = toolbarStrip,
                [StudioPalette.DockBackdropToken] = dockBackdrop,
                [StudioPalette.DockPanelHeaderToken] = dockPanelHeader,
                [StudioPalette.DockTabStripToken] = dockTabStrip,
                [StudioPalette.DockTabActiveToken] = dockTabActive,
                [StudioPalette.EmptyDesignerCanvasToken] = emptyDesignerCanvas,
                [StudioPalette.EmptyDesignerGridLineToken] = emptyDesignerGridLine
            };
        }

        /// <summary>Тема, которой принадлежит этот набор токенов.</summary>
        public StudioTheme Theme { get; }

        /// <summary>Признак тёмной темы — проекция <see cref="Theme"/> для сообщений и старых вызовов.</summary>
        public bool IsDark => Theme == StudioTheme.Dark;

        /// <summary>Единственный фон всего: окно, панели, заголовки, вкладки, контент документов, дизайнер.</summary>
        public Color Surface => Get(StudioPalette.SurfaceToken);

        /// <summary>Фон неактивной вкладки — первый шаг яркости от <see cref="Surface"/>.</summary>
        public Color SurfaceAlt => Get(StudioPalette.SurfaceAltToken);

        /// <summary>Фон под курсором.</summary>
        public Color Hover => Get(StudioPalette.HoverToken);

        /// <summary>Выбранное состояние.</summary>
        public Color Selected => Get(StudioPalette.SelectedToken);

        /// <summary>Фон выбранной (активной) вкладки: светлее <see cref="SurfaceAlt"/>, но темнее <see cref="Selected"/>.</summary>
        public Color TabActive => Get(StudioPalette.TabActiveToken);

        /// <summary>Hairline-разделитель 1px между зонами.</summary>
        public Color Separator => Get(StudioPalette.SeparatorToken);

        /// <summary>Усиленный hairline: внешняя граница плавающего окна, hover ресайзера.</summary>
        public Color SeparatorStrong => Get(StudioPalette.SeparatorStrongToken);

        /// <summary>
        /// Линия-разделитель меню: светлее <see cref="Separator"/> (эталон — <c>#757575</c> в тёмной теме).
        /// Именно этой кистью рисуется линия разделителя в меню студии, а не <c>Separator</c>.
        /// </summary>
        public Color MenuSeparator => Get(StudioPalette.MenuSeparatorToken);

        /// <summary>Основной текст.</summary>
        public Color Foreground => Get(StudioPalette.ForegroundToken);

        /// <summary>Неактивные вкладки и подписи.</summary>
        public Color ForegroundMuted => Get(StudioPalette.ForegroundMutedToken);

        /// <summary>Фон кнопки закрытия под курсором (единственный не-нейтральный токен, системная семантика).</summary>
        public Color CloseHoverBackground => Get(StudioPalette.CloseHoverBackgroundToken);

        /// <summary>Текст кнопки закрытия под курсором.</summary>
        public Color CloseHoverForeground => Get(StudioPalette.CloseHoverForegroundToken);

        /// <summary>Заливка рамки при перетаскивании вкладки: Surface @15%.</summary>
        public Color OverlayFill => Get(StudioPalette.OverlayFillToken);

        /// <summary>Обводка рамки при перетаскивании вкладки.</summary>
        public Color OverlayStroke => Get(StudioPalette.OverlayStrokeToken);

        /// <summary>Фон полосы заголовка главного окна (макет2: #202020).</summary>
        public Color TitleBarStrip => Get(StudioPalette.TitleBarStripToken);

        /// <summary>Фон строки меню (макет2: #1F2229 — холодный серый, чуть светлее заголовка).</summary>
        public Color MenuStrip => Get(StudioPalette.MenuStripToken);

        /// <summary>Фон блока кнопок под меню (макет2: #1B1C21 — темнее строки меню).</summary>
        public Color ToolbarStrip => Get(StudioPalette.ToolbarStripToken);

        /// <summary>Подложка под док-панелями: зазоры и поле вокруг панелей (макет2: #141519).</summary>
        public Color DockBackdrop => Get(StudioPalette.DockBackdropToken);

        /// <summary>Полоса заголовка док-панели (макет2: #272A33).</summary>
        public Color DockPanelHeader => Get(StudioPalette.DockPanelHeaderToken);

        /// <summary>Полоса вкладок док-панели (макет2: #191C22).</summary>
        public Color DockTabStrip => Get(StudioPalette.DockTabStripToken);

        /// <summary>Активная вкладка док-панели (макет2: #383E4C — холодная пилюля).</summary>
        public Color DockTabActive => Get(StudioPalette.DockTabActiveToken);

        /// <summary>Полотно сетки заглушки пустого дизайнера (макет2: #141519).</summary>
        public Color EmptyDesignerCanvas => Get(StudioPalette.EmptyDesignerCanvasToken);

        /// <summary>Линия сетки заглушки пустого дизайнера (макет2: #26272E).</summary>
        public Color EmptyDesignerGridLine => Get(StudioPalette.EmptyDesignerGridLineToken);

        /// <summary>Все токены палитры (имя → цвет).</summary>
        public IReadOnlyDictionary<string, Color> Tokens => _tokens;

        /// <summary>Цвет токена по имени.</summary>
        public Color Get(string tokenName)
        {
            return tokenName == null || !_tokens.TryGetValue(tokenName, out Color color)
                ? throw new ArgumentOutOfRangeException(nameof(tokenName), tokenName, "неизвестный токен палитры студии")
                : color;
        }

        /// <summary>Пробует получить цвет токена по имени.</summary>
        public bool TryGet(string tokenName, out Color color)
        {
            color = default;
            return tokenName != null && _tokens.TryGetValue(tokenName, out color);
        }
    }
}
