using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RPA.Helpers;

namespace AiRpaStudio.Tests;

/// <summary>
/// Этап 4 плана (docs\Vs2026_Theme_Plan.md, §8 п.4): тесты-стражи по тексту
/// <c>AvalonDock.Themes.Metro\Theme.xaml</c> + проверка, что словарь темы реально загружается.
/// Тема ~2000 строк, поэтому регрессы ловятся регексами и полной загрузкой словаря, а не глазами.
/// </summary>
[Apartment(ApartmentState.STA)]
public class ThemeXamlTests
{
    private static string ReadTheme()
    {
        string path = Path.Combine(FindRepositoryRoot(), "AvalonDock.Themes.Metro", "Theme.xaml");
        Assert.That(File.Exists(path), Is.True, $"не найден {path}");
        return File.ReadAllText(path);
    }

    [Test]
    public void ThemeXaml_UsesNoLegacyAccentBrushes()
    {
        string text = ReadTheme();

        Match legacy = Regex.Match(text, "AvalonDock_ThemeMetro_BaseColor[1-7]", RegexOptions.None, TimeSpan.FromSeconds(2));

        Assert.That(legacy.Success, Is.False,
            $"шаблон ссылается на legacy-кисть {legacy.Value}: она объявлена акцентной (#DC143C/#FF8C00) — " +
            "используйте нейтральные ключи AvalonDock_Surface/_Foreground/_Separator/_Selection");
    }

    [Test]
    public void ThemeXaml_HasNoHardcodedColors()
    {
        string text = ReadTheme();

        MatchCollection colors = Regex.Matches(text, "#[0-9A-Fa-f]{6,8}", RegexOptions.None, TimeSpan.FromSeconds(2));

        Assert.That(colors.Count, Is.Zero,
            "в теме остались зашитые цвета: " + string.Join(", ", colors.Cast<Match>().Select(m => m.Value)));
    }

    [Test]
    public void ThemeXaml_HasNoLightArtifacts()
    {
        string text = ReadTheme();

        foreach (string offender in new[]
                 {
                     "AliceBlue",
                     "Background=\"White\"",
                     "SystemColors.Highlight",
                     "LinearGradientBrush",
                     "_Black.png",
                     "_Dark.png",
                     "Consolas"
                 })
        {
            Assert.That(text, Does.Not.Contain(offender), $"в теме остался артефакт светлой/акцентной темы: {offender}");
        }
    }

    [Test]
    public void ThemeXaml_ButtonStylesHaveHoverStates()
    {
        string text = ReadTheme();

        foreach (string styleKey in new[]
                 {
                     "AvalonDock_ThemeMetro_ToolButtonStyle",
                     "AvalonDock_ThemeMetro_ButtonStyle"
                 })
        {
            Match block = Regex.Match(text,
                $"<Style x:Key=\"{styleKey}\".*?</Style>",
                RegexOptions.Singleline,
                TimeSpan.FromSeconds(2));

            Assert.That(block.Success, Is.True, $"не найден стиль {styleKey}");
            Assert.That(block.Value, Does.Contain("IsMouseOver"), $"{styleKey} должен реагировать на hover");
            Assert.That(block.Value, Does.Contain("Value=\"{DynamicResource AvalonDock_SelectionHover}\""),
                $"{styleKey}: hover должен быть AvalonDock_SelectionHover");
            Assert.That(block.Value, Does.Contain("CornerRadius=\"4\""), $"{styleKey}: скругление кнопки — 4");
        }
    }

    [Test]
    public void ThemeXaml_PanesAndDocumentsUseHairlines()
    {
        string text = ReadTheme();

        Assert.That(text, Does.Contain("{DynamicResource AvalonDock_Separator}"), "hairline панелей/документов");

        Match resizer = Regex.Match(text,
            "<Style x:Key=\"\\{x:Type avalonDockControls:LayoutGridResizerControl\\}\".*?</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.That(resizer.Success, Is.True, "не найден стиль ресайзера панелей");
        Assert.That(resizer.Value, Does.Contain("Value=\"Transparent\""),
            "в покое ресайзер линии не рисует — зоны разделяет рамка панели (правило 6)");
        Assert.That(resizer.Value, Does.Contain("AvalonDock_SeparatorStrong"), "при hover ресайзер подсвечивается");
        Assert.That(Regex.IsMatch(resizer.Value, "Value=\"\\{DynamicResource AvalonDock_Separator\\}\""), Is.False,
            "постоянной линии в ресайзере быть не должно: между панелями осталась бы третья линия");
    }

    [Test]
    public void ThemeXaml_PaneFramesAreOnePixel()
    {
        string text = ReadTheme();

        // Панели главного окна (P-01…P-07): рамка 1px, у активной — SeparatorStrong.
        string anchorablePane = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_AnchorablePaneControlStyle\"",
            "<!--tabs-->");

        Assert.That(Regex.IsMatch(anchorablePane, "<Setter Property=\"BorderThickness\"\\s+Value=\"1\" />"), Is.True,
            "панель anchorable должна быть обведена рамкой 1px");
        Assert.That(anchorablePane, Does.Contain("{DynamicResource AvalonDock_Separator}"),
            "рамка неактивной панели — AvalonDock_Separator");
        Assert.That(anchorablePane, Does.Contain("x:Name=\"HeaderStrip\""),
            "полоса табов должна входить в рамку панели");
        Assert.That(Regex.Matches(anchorablePane,
                "TargetName=\"HeaderStrip\"\\s+Property=\"BorderThickness\"\\s+Value=\"0\"",
                RegexOptions.None,
                TimeSpan.FromSeconds(2)).Count, Is.EqualTo(2),
            "рамку полосы табов надо гасить дважды: внутри плавающего окна и у панели с одной вкладкой (иначе 2px на нижней кромке)");
        Assert.That(anchorablePane, Does.Contain("Model.SelectedContent.IsActive"),
            "рамка должна усиливаться у активной панели");
        Assert.That(anchorablePane, Does.Contain("{DynamicResource AvalonDock_SeparatorStrong}"),
            "активная панель — AvalonDock_SeparatorStrong");
        Assert.That(anchorablePane, Does.Contain("Model.IsHostedInFloatingWindow"),
            "внутри плавающего окна панель рамку не рисует (иначе двойная линия)");

        // Панель документов (P-08).
        string documentPane = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentPaneControlStyle\"",
            "<Setter Property=\"ItemContainerStyle\">");

        Assert.That(documentPane, Does.Contain("BorderThickness=\"1,1,1,0\""),
            "шапка документа должна быть в рамке с трёх сторон");
        Assert.That(Regex.IsMatch(documentPane, "<Border x:Name=\"ContentPanel\"[\\s\\S]*?BorderThickness=\"1\""), Is.True,
            "контент документа должен быть в рамке 1px");
        Assert.That(documentPane, Does.Contain("Model.IsHostedInFloatingWindow"),
            "внутри плавающего окна панель документов рамку не рисует");
        Assert.That(documentPane, Does.Contain("{DynamicResource AvalonDock_SeparatorStrong}"),
            "активная панель документов — AvalonDock_SeparatorStrong");

        // Панель автоскрытия (W-10): рамку рисует вложенный LayoutAnchorableControl.
        string autoHide = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_AutoHideAnchorableStyle\"",
            "AvalonDock_ThemeMetro_NavigatorWindowListBoxItemFocusVisual");

        Assert.That(Regex.IsMatch(autoHide, "<Setter Property=\"BorderThickness\"\\s+Value=\"1\" />"), Is.True,
            "стиль автоскрытия должен рисовать рамку 1px");
        Assert.That(autoHide, Does.Contain("AnchorableStyle"),
            "рамку автоскрытию даёт AnchorableStyle у LayoutAutoHideWindowControl");

        // Плавающие окна (W-06, W-07): активность передаётся рамкой окна, а не заливкой заголовка.
        foreach (string styleKey in new[]
                 {
                     "LayoutDocumentFloatingWindowControl",
                     "LayoutAnchorableFloatingWindowControl"
                 })
        {
            string floating = Segment(text,
                $"TargetType=\"{{x:Type avalonDockControls:{styleKey}}}\">",
                "\n    <Style ");

            MatchCollection strong = Regex.Matches(floating,
                "Property=\"([A-Za-z.]+)\"\\s+Value=\"\\{DynamicResource AvalonDock_SeparatorStrong\\}\"",
                RegexOptions.None,
                TimeSpan.FromSeconds(2));

            Assert.That(strong.Count, Is.GreaterThan(0),
                $"{styleKey}: активное плавающее окно должно подсвечиваться рамкой");

            foreach (Match match in strong.Cast<Match>())
            {
                Assert.That(match.Groups[1].Value, Is.EqualTo("BorderBrush"),
                    $"{styleKey}: SeparatorStrong допустим только как BorderBrush — активность не передаётся заливкой");
            }
        }
    }

    [Test]
    public void ThemeXaml_WindowsAreRounded()
    {
        string text = ReadTheme();

        Assert.That(text, Does.Not.Contain("CornerRadius=\"0\""), "у окон остался прямой угол");
        Assert.That(Regex.Matches(text, "CornerRadius=\"8\"", RegexOptions.None, TimeSpan.FromSeconds(2)).Count,
            Is.GreaterThanOrEqualTo(2), "плавающий документ и плавающая панель должны быть скруглены на 8");
    }

    [Test]
    public void ThemeXaml_DockPanelsAreRoundedAndTinted()
    {
        string text = ReadTheme();

        // Макет2: плита панели скруглена на 3 DIP и содержимое обрезано по тому же контуру —
        // у панели anchorable и у панели документов.
        Assert.That(Regex.Matches(text, "avalonDockThemes:RoundedClip\\.Radius=\"3\"",
                RegexOptions.None, TimeSpan.FromSeconds(2)).Count, Is.EqualTo(2),
            "скруглённая обрезка должна стоять у панели anchorable и у панели документов");

        // Три уровня фона панели + подложка под панелями — свои кисти макета.
        foreach (string key in new[]
                 {
                     "AvalonDock_Backdrop",
                     "AvalonDock_PanelHeader",
                     "AvalonDock_TabStrip",
                     "AvalonDock_PanelTabActive"
                 })
        {
            Assert.That(text, Does.Contain($"{{DynamicResource {key}}}"),
                $"тема не использует кисть макета {key}");
        }

        // Полоса вкладок, активная вкладка и заголовок панели берут свои кисти макета.
        string anchorablePane = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_AnchorablePaneControlStyle\"",
            "<!--AnchorablePaneTitle-->");
        Assert.That(anchorablePane, Does.Contain("Background=\"{DynamicResource AvalonDock_TabStrip}\""),
            "полоса вкладок панели — кисть макета");
        Assert.That(anchorablePane, Does.Contain("{DynamicResource AvalonDock_PanelTabActive}"),
            "активная вкладка панели — пилюля макета");

        string documentPane = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentPaneControlStyle\"",
            "<Setter Property=\"ItemContainerStyle\">");
        Assert.That(documentPane, Does.Contain("Background=\"{DynamicResource AvalonDock_TabStrip}\""),
            "полоса вкладок документов — кисть макета");

        string paneTitle = Segment(text,
            "<Style TargetType=\"avalonDockControls:AnchorablePaneTitle\">",
            "<DataTemplate x:Key=\"AvalonDock_ThemeMetro_AnchorableTitleTemplate\">");
        Assert.That(paneTitle, Does.Contain("Background=\"{DynamicResource AvalonDock_PanelHeader}\""),
            "заголовок панели — своя полоса макета, а не плита панели");
        Assert.That(paneTitle, Does.Contain("CornerRadius=\"3,3,0,0\""),
            "верхние углы заголовка панели скруглены");

        // Зазор между панелями 6 DIP даёт невидимый ресайзер; поле от края окна дают пустые полосы автоскрытия.
        Assert.That(Regex.IsMatch(text, "<Setter Property=\"GridSplitterWidth\"\\s+Value=\"6\" />"), Is.True,
            "зазор между панелями по горизонтали — 6 DIP (макет2: ≈8 px снимка)");
        Assert.That(Regex.IsMatch(text, "<Setter Property=\"GridSplitterHeight\"\\s+Value=\"6\" />"), Is.True,
            "зазор между панелями по вертикали — 6 DIP");

        // Скругление идёт по рамке плиты: верхние углы у контента, нижние — у полосы вкладок.
        Assert.That(text, Does.Contain("CornerRadius=\"3,3,0,0\""), "верхние углы плиты панели скруглены");
        Assert.That(text, Does.Contain("CornerRadius=\"0,0,3,3\""), "нижние углы плиты панели скруглены");
    }

    /// <summary>
    /// Макет2: вкладка панели — переключатель табов, а не отдельная кнопка внутри полосы. Активная
    /// залита на всю высоту полосы (от кромки до кромки), поэтому у неё нет ни отступов, ни скругления,
    /// ни собственной рамки; hover неактивной тоже заливает (рамки, которую можно было бы подсветить,
    /// у вкладки нет).
    /// </summary>
    [Test]
    public void ThemeXaml_PaneTabIsFilledLikeATabSwitcher()
    {
        string text = ReadTheme();
        string tabStyle = Segment(text, "<!--tabs-->", "<Setter Property=\"ItemTemplate\">");

        Match bd = Regex.Match(tabStyle,
            "<Border x:Name=\"Bd\"[^>]*>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.That(bd.Success, Is.True, "в шаблоне вкладки панели нет Border x:Name=\"Bd\"");
        Assert.That(bd.Value, Does.Not.Contain("Margin="),
            "вкладка обязана занимать всю полосу: отступы превращают её в отдельную кнопку");
        Assert.That(bd.Value, Does.Not.Contain("CornerRadius="),
            "у вкладки-переключателя нет скругления — углы полосы обрезает RoundedClip панели");
        Assert.That(bd.Value, Does.Not.Contain("BorderThickness="),
            "своей рамки у вкладки нет: сверху её ограничивает hairline полосы, снизу — рамка панели");
        Assert.That(bd.Value, Does.Contain("Background=\"Transparent\""),
            "неактивная вкладка фон не рисует — видна полоса вкладок");

        Assert.That(tabStyle, Does.Contain("{DynamicResource AvalonDock_PanelTabActive}"),
            "активная вкладка заливается цветом макета (Dock.TabActive)");
        Assert.That(Regex.IsMatch(tabStyle,
                "<Setter TargetName=\"Bd\"\\s+Property=\"Background\"\\s+Value=\"\\{DynamicResource AvalonDock_Hover\\}\"",
                RegexOptions.None,
                TimeSpan.FromSeconds(2)), Is.True,
            "hover неактивной вкладки — заливка AvalonDock_Hover, потому что рамки у вкладки нет");
    }

    [Test]
    public void ThemeXaml_EveryDynamicResourceKeyIsWrittenByStudio()
    {
        string text = ReadTheme();

        MatchCollection keys = Regex.Matches(text, "\\{DynamicResource (AvalonDock_[A-Za-z0-9_]+)\\}",
            RegexOptions.None, TimeSpan.FromSeconds(2));

        Assert.That(keys.Count, Is.GreaterThan(0));

        List<string> unknown = keys
            .Cast<Match>()
            .Select(m => m.Groups[1].Value)
            .Where(key => !key.StartsWith("AvalonDock_ThemeMetro_", StringComparison.Ordinal))
            .Distinct()
            .Where(key => !DockingThemeBrushes.AllKeys.Contains(key))
            .ToList();

        Assert.That(unknown, Is.Empty,
            "тема ссылается на кисти, которые никто не записывает (в тёмной теме они останутся светлыми): " +
            string.Join(", ", unknown));
    }

    [Test]
    public void ThemeXaml_UsesOnlyDeclaredGlyphs()
    {
        string text = ReadTheme();

        MatchCollection used = Regex.Matches(text, "\\{StaticResource (AvalonDock_Glyph[A-Za-z0-9_]*)\\}",
            RegexOptions.None, TimeSpan.FromSeconds(2));
        MatchCollection declared = Regex.Matches(text, "x:Key=\"(AvalonDock_Glyph[A-Za-z0-9_]*)\"",
            RegexOptions.None, TimeSpan.FromSeconds(2));

        Assert.That(used.Count, Is.GreaterThan(0), "кнопки панелей должны рисоваться векторными глифами");

        HashSet<string> declaredKeys = declared.Cast<Match>().Select(m => m.Groups[1].Value).ToHashSet();
        List<string> missing = used
            .Cast<Match>()
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .Where(key => !declaredKeys.Contains(key))
            .ToList();

        Assert.That(missing, Is.Empty, "глиф не объявлен: " + string.Join(", ", missing));
    }

    [Test]
    public void ThemeXaml_LoadsWithoutErrors()
    {
        // Полный разбор XAML ловит синтаксис, неизвестные типы и битые ссылки на объявленные ресурсы.
        var dictionary = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(ReadTheme());

        Assert.That(dictionary.Keys.Count, Is.GreaterThan(0), "словарь темы пуст");

        foreach (string key in new[] { "AvalonDock_GlyphClose", "AvalonDock_GlyphMenu", "AvalonDock_GlyphPin" })
        {
            Assert.That(dictionary.Contains(key), Is.True, $"в теме нет ресурса {key}");
        }
    }

    // --- Пункт «тема не применена к переключателю вкладок в докпанели документов» (P-08). ---

    [Test]
    public void ThemeXaml_DocumentTabTemplateDrawsStates()
    {
        string text = ReadTheme();

        string style = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentPaneControlStyle\"",
            "<Setter Property=\"ItemTemplate\">");

        Assert.Multiple(() =>
        {
            // В исходном шаблоне вкладки был только Grid: BorderBrush менялся у самого TabItem,
            // который рамку не рисует, — hover и выделение не были видны вообще.
            Assert.That(style, Does.Contain("<Border x:Name=\"TabBorder\""),
                "шаблон вкладки документа должен рисовать Border (иначе состояния не видны)");
            Assert.That(style, Does.Contain("BorderThickness=\"1,1,1,0\""),
                "у вкладки документа должна быть hairline-рамка");
            Assert.That(style, Does.Contain("{DynamicResource AvalonDock_Base}"),
                "фон неактивной вкладки — AvalonDock_Base");
            Assert.That(style, Does.Contain("{DynamicResource AvalonDock_Hover}"),
                "hover вкладки должен брать AvalonDock_Hover");
            Assert.That(style, Does.Contain("{DynamicResource AvalonDock_Active}"),
                "выбранная вкладка — AvalonDock_Active");
            Assert.That(style, Does.Contain("{DynamicResource AvalonDock_Separator}"),
                "рамка вкладки — hairline AvalonDock_Separator");
            Assert.That(style, Does.Not.Contain("TabBackground"),
                "мёртвый Grid TabBackground вернулся: BorderBrush у него не рисуется");
        });

        // Все сеттеры рамки внутри шаблона обязаны быть адресованы Border шаблона (TargetName),
        // иначе они меняют свойство, которое ничем не отрисовывается.
        string template = Segment(style,
            "<ControlTemplate TargetType=\"{x:Type TabItem}\">",
            "</ControlTemplate>");

        List<string> untargeted = Regex.Matches(template,
                "<Setter\\b[^>]*/>",
                RegexOptions.None,
                TimeSpan.FromSeconds(2))
            .Cast<Match>()
            .Select(match => match.Value.Replace("\n", " ").Replace("\r", " "))
            .Where(value => value.Contains("Property=\"BorderBrush\"") && !value.Contains("TargetName="))
            .ToList();

        Assert.That(untargeted, Is.Empty,
            "BorderBrush задаётся у TabItem, а не у Border шаблона — рамка не появится: " +
            string.Join(" | ", untargeted));
    }

    [Test]
    public void ThemeXaml_DocumentTabCloseButtonHoversNeutral()
    {
        string text = ReadTheme();

        Match closeStyle = Regex.Match(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentCloseButtonStyle\".*?</Style>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.That(closeStyle.Success, Is.True, "нет стиля кнопки закрытия вкладки документа");
        Assert.That(closeStyle.Value, Does.Contain("IsMouseOver"), "крестик вкладки должен реагировать на hover");
        Assert.That(closeStyle.Value, Does.Contain("Value=\"{DynamicResource AvalonDock_SelectionHover}\""),
            "hover крестика — нейтральная подсветка AvalonDock_SelectionHover");
        Assert.That(closeStyle.Value, Does.Not.Contain("AvalonDock_CloseHover"),
            "красная семантика закрытия в шапке вкладок не используется: крестик лишь подсвечивает фон");
        Assert.That(closeStyle.Value, Does.Contain("AvalonDock_ThemeMetro_ButtonStyle"),
            "стиль кнопки закрытия наследует общий стиль кнопок темы");

        string tabItem = Segment(text,
            "<!--#region LayoutDocumentTabItem  -->",
            "<!--#endregion LayoutDocumentTabItem  -->");

        Assert.That(tabItem, Does.Contain("AvalonDock_ThemeMetro_DocumentCloseButtonStyle"),
            "кнопка закрытия вкладки документа должна использовать стиль с hover");
        Assert.That(tabItem, Does.Not.Contain("AvalonDock_CloseHover"),
            "шаблон вкладки документа не перекрашивает крестик в семантику закрытия");
        Assert.That(tabItem, Does.Not.Contain("SourceName=\"DocumentCloseButton\""),
            "hover крестика не должен менять состояние глифа: подсвечивается только фон кнопки");

        Match glyph = Regex.Match(tabItem,
            "<Path x:Name=\"PART_ImgPinClose\"[^>]*/>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.That(glyph.Success, Is.True, "в шаблоне вкладки документа нет глифа PART_ImgPinClose");
        Assert.That(glyph.Value, Does.Contain("{DynamicResource AvalonDock_Foreground}"),
            "глиф крестика во всех состояниях — AvalonDock_Foreground");
    }

    [Test]
    public void DocumentTabStyle_RendersPaletteBrushes()
    {
        ResourceDictionary dictionary = LoadThemeDictionary();

        Style tabStyle = DocumentTabContainerStyle(dictionary);
        Color baseColor = Color.FromRgb(0x10, 0x10, 0x10);
        Color activeColor = Color.FromRgb(0x20, 0x20, 0x20);
        Color hoverColor = Color.FromRgb(0x30, 0x30, 0x30);
        Color separatorColor = Color.FromRgb(0x40, 0x40, 0x40);

        Border selected = BuildTabBorder(tabStyle, baseColor, hoverColor, activeColor, separatorColor, isSelected: true);
        Border regular = BuildTabBorder(tabStyle, baseColor, hoverColor, activeColor, separatorColor, isSelected: false);

        Assert.Multiple(() =>
        {
            Assert.That(ColorOf(regular.Background), Is.EqualTo(baseColor),
                "неактивная вкладка документа должна брать фон AvalonDock_Base");
            Assert.That(ColorOf(selected.Background), Is.EqualTo(activeColor),
                "выбранная вкладка документа светлее неактивной (AvalonDock_Active)");
            Assert.That(ColorOf(selected.BorderBrush), Is.EqualTo(separatorColor),
                "у выбранной вкладки — hairline AvalonDock_Separator");
        });
    }
    // --- Пункт «шеврон панели документов и меню открытых документов» (P-09). ---

    /// <summary>Имя рамки меню в шаблоне темы (по нему тест находит кромку для замера отступа).</summary>
    private const string AvalonDockMenuBorderPartName = "MenuBorder";

    /// <summary>
    /// Пустая колонка иконки эталонного пункта меню (<c>Margin 0,0,8,0</c> у презентера <c>Icon</c> в
    /// <see cref="StudioMenuTheme"/>): у пунктов меню списка документов иконки нет, но отступ эталона
    /// сохраняется — иначе подпись прилипала бы к кромке меню.
    /// </summary>
    private const double StudioMenuIconColumnGap = 8d;

    /// <summary>
    /// Отступ подписи пункта от внешней кромки меню: 1 px рамки + 4 px padding панели + 20 px padding
    /// пункта (12 px эталонного пункта + <see cref="StudioMenuIconColumnGap"/>). Это те же 26 px чернил,
    /// что на снимке эталона: 25 px сеттеров + 1 px свисания глифа.
    /// </summary>
    private static readonly double StudioMenuTextInset = 1d
        + StudioMenuTheme.MenuPadding
        + StudioMenuTheme.ItemPaddingHorizontal
        + StudioMenuIconColumnGap;

    [Test]
    public void ThemeXaml_DocumentPaneChevronHasThreePixelRightInset()
    {
        string text = ReadTheme();

        string style = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentPaneControlStyle\"",
            "<Setter Property=\"ItemTemplate\">");

        Match chevron = Regex.Match(style,
            "<avalonDockControls:DropDownButton x:Name=\"MenuDropDownButton\".*?>",
            RegexOptions.Singleline,
            TimeSpan.FromSeconds(2));

        Assert.That(chevron.Success, Is.True, "в шапке панели документов нет шеврона MenuDropDownButton");
        Assert.That(chevron.Value, Does.Contain("Margin=\"0,0,3,0\""),
            "шеврон списка открытых документов должен отступать от правой кромки панели на 3 px");
    }

    // --- Пункт «кнопки заголовка док-панели мелкие и слипаются» ---

    /// <summary>
    /// Кнопки заголовка панели (Положение Окна, Скрывать Автоматически, Скрыть) стояли вплотную друг к другу
    /// и прилипали к правой рамке панели: плитка 12×12 без отступов, глиф 10 px. Теперь плитка 20×20,
    /// глиф 11×11 (в 1,1 раза крупнее прежних), зазор между плитками 4 px, от правой кромки панели — 6 px.
    /// </summary>
    [Test]
    public void ThemeXaml_AnchorablePaneTitleButtonsAreScaledAndSpaced()
    {
        string text = ReadTheme();

        string style = Segment(text,
            "<!--AnchorablePaneTitle-->",
            "<DataTemplate x:Key=\"AvalonDock_ThemeMetro_AnchorableTitleTemplate\">");

        var buttons = new Dictionary<string, string>
        {
            ["MenuDropDownButton"] = "0,0,4,0",
            ["PART_AutoHidePin"] = "0,0,4,0",
            ["PART_HidePin"] = "0,0,6,0"
        };

        Assert.That(style, Does.Contain("UseLayoutRounding=\"True\""),
            "в шаблоне заголовка панели должно быть округление раскладки — иначе кнопки и глифы встают на полпикселя");

        Assert.Multiple(() =>
        {
            foreach (KeyValuePair<string, string> button in buttons)
            {
                Match element = Regex.Match(style,
                    "x:Name=\"" + button.Key + "\"[^>]*>",
                    RegexOptions.Singleline,
                    TimeSpan.FromSeconds(2));

                Assert.That(element.Success, Is.True, "в заголовке панели нет кнопки " + button.Key);
                Assert.That(element.Value, Does.Contain("Width=\"20\""),
                    button.Key + ": плитка кнопки должна быть 20 px по ширине");
                Assert.That(element.Value, Does.Contain("Height=\"20\""),
                    button.Key + ": плитка кнопки должна быть 20 px по высоте");
                Assert.That(element.Value, Does.Contain("Margin=\"" + button.Value + "\""),
                    button.Key + ": кнопке нужен горизонтальный отступ — иначе плашки слипаются, а крестик прилипает к рамке");
            }

            foreach (string glyph in new[] { "PART_ImgMenuPin", "PART_ImgAutoHidePin", "PART_ImgHidePin" })
            {
                Match path = Regex.Match(style,
                    "<Path x:Name=\"" + glyph + "\"[^>]*/>",
                    RegexOptions.Singleline,
                    TimeSpan.FromSeconds(2));

                Assert.That(path.Success, Is.True, "в кнопках заголовка панели нет глифа " + glyph);
                Assert.That(path.Value, Does.Contain("Width=\"11\" Height=\"11\""),
                    glyph + ": глиф в 1,1 раза крупнее прежних 10 px, то есть 11 px");
                Assert.That(path.Value, Does.Contain("Margin=\"1,1,0,0\""),
                    glyph + ": глиф сдвинут на 1 px от левого/верхнего края — иначе 11 px в 18 px дают смещение 3.5 px (полпикселя)");
            }
        });
    }

    /// <summary>
    /// Материализация предыдущего стража: кнопки заголовка панели действительно раскладываются с зазором
    /// и не прижимаются к правой кромке. Текстовые проверки выше следят за числами в XAML, эта — за тем,
    /// что раскладка их использует (ширина плитки 20, зазор 4, отступ справа 6).
    /// </summary>
    [Test]
    public void AnchorablePaneTitle_ButtonsAreLaidOutWithGaps()
    {
        ResourceDictionary dictionary = LoadThemeDictionary();
        Style titleStyle = dictionary[typeof(AvalonDock.Controls.AnchorablePaneTitle)] as Style;

        Assert.That(titleStyle, Is.Not.Null, "в теме нет неявного стиля AnchorablePaneTitle");

        var title = new AvalonDock.Controls.AnchorablePaneTitle { Style = titleStyle };

        foreach (string key in new[]
                 {
                     "AvalonDock_Surface",
                     "AvalonDock_Separator",
                     "AvalonDock_Foreground",
                     "AvalonDock_ForegroundMuted"
                 })
        {
            title.Resources[key] = FrozenBrush(Color.FromRgb(0x20, 0x20, 0x20));
        }

        // Шрифт — отдельный ключ (не кисть): значение берётся у студии, как и в рантайме.
        title.Resources["Studio.FontFamily"] = StudioFonts.UiFont;

        title.Measure(new Size(400, 24));
        title.Arrange(new Rect(0, 0, 400, 24));

        FrameworkElement Button(string name)
        {
            FrameworkElement element = XamlHelper.FindVisualChildren<FrameworkElement>(title)
                .FirstOrDefault(candidate => candidate.Name == name);

            Assert.That(element, Is.Not.Null, "в шаблоне заголовка панели нет элемента " + name);
            return element;
        }

        FrameworkElement menu = Button("MenuDropDownButton");
        FrameworkElement autoHide = Button("PART_AutoHidePin");
        FrameworkElement hide = Button("PART_HidePin");

        double menuLeft = menu.TransformToAncestor(title).Transform(new Point(0, 0)).X;
        double autoHideLeft = autoHide.TransformToAncestor(title).Transform(new Point(0, 0)).X;
        double hideLeft = hide.TransformToAncestor(title).Transform(new Point(0, 0)).X;

        Assert.Multiple(() =>
        {
            Assert.That(menu.ActualWidth, Is.EqualTo(20d).Within(0.5d), "плитка кнопки «Положение Окна» — 20 px");
            Assert.That(autoHide.ActualWidth, Is.EqualTo(20d).Within(0.5d), "плитка кнопки «Скрывать Автоматически» — 20 px");
            Assert.That(hide.ActualWidth, Is.EqualTo(20d).Within(0.5d), "плитка кнопки «Скрыть» — 20 px");

            Assert.That(autoHideLeft - (menuLeft + menu.ActualWidth), Is.EqualTo(4d).Within(0.5d),
                "между меню и пином должен быть зазор 4 px (иначе плашки ховера слипаются)");
            Assert.That(hideLeft - (autoHideLeft + autoHide.ActualWidth), Is.EqualTo(4d).Within(0.5d),
                "между пином и крестиком должен быть зазор 4 px");
            Assert.That(title.ActualWidth - (hideLeft + hide.ActualWidth), Is.EqualTo(6d).Within(0.5d),
                "крестик не должен прилипать к правой кромке панели — отступ 6 px");
        });
    }

    /// <summary>
    /// Игла пина «растворялась»: глиф 11×11 в плитке 20×20 (после рамки 1 px под содержимое остаётся 18×18)
    /// центрировался со смещением 3.5 px, то есть вставал на полпикселя, и нижние строки иглы получали
    /// половинную альфу. Теперь в шаблоне заголовка включено округление раскладки, а глифы сдвинуты на 1 px
    /// от левого и верхнего края — бокс глифа ложится на целые пиксели при любой высоте полосы заголовка.
    /// </summary>
    [Test]
    public void AnchorablePaneTitle_GlyphBoxesLandOnWholePixels()
    {
        ResourceDictionary dictionary = LoadThemeDictionary();
        Style titleStyle = dictionary[typeof(AvalonDock.Controls.AnchorablePaneTitle)] as Style;

        Assert.That(titleStyle, Is.Not.Null, "в теме нет неявного стиля AnchorablePaneTitle");

        foreach (double height in new[] { 20d, 21d, 24d })
        {
            var title = new AvalonDock.Controls.AnchorablePaneTitle { Style = titleStyle };

            foreach (string key in new[]
                     {
                         "AvalonDock_Surface",
                         "AvalonDock_Separator",
                         "AvalonDock_Foreground",
                         "AvalonDock_ForegroundMuted"
                     })
            {
                title.Resources[key] = FrozenBrush(Color.FromRgb(0x20, 0x20, 0x20));
            }

            // Шрифт — отдельный ключ (не кисть): значение берётся у студии, как и в рантайме.
            title.Resources["Studio.FontFamily"] = StudioFonts.UiFont;

            title.Measure(new Size(400, height));
            title.Arrange(new Rect(0, 0, 400, height));

            DpiScale dpi = VisualTreeHelper.GetDpi(title);

            foreach (string name in new[] { "PART_ImgMenuPin", "PART_ImgAutoHidePin", "PART_ImgHidePin" })
            {
                System.Windows.Shapes.Path glyph = XamlHelper.FindVisualChildren<System.Windows.Shapes.Path>(title)
                    .FirstOrDefault(candidate => candidate.Name == name);

                Assert.That(glyph, Is.Not.Null, "в шаблоне заголовка панели нет глифа " + name);

                Point origin = glyph.TransformToAncestor(title).Transform(new Point(0, 0));
                double deviceX = origin.X * dpi.DpiScaleX;
                double deviceY = origin.Y * dpi.DpiScaleY;

                Assert.Multiple(() =>
                {
                    Assert.That(deviceX, Is.EqualTo(Math.Round(deviceX)).Within(0.01),
                        $"{name}: бокс глифа (полоса {height} px) встал на полпиксель по X — кромки чернил размываются");
                    Assert.That(deviceY, Is.EqualTo(Math.Round(deviceY)).Within(0.01),
                        $"{name}: бокс глифа (полоса {height} px) встал на полпиксель по Y — у пина теряется нижняя строка иглы");
                });
            }
        }
    }

    [Test]
    public void ThemeXaml_DocumentPaneMenuUsesOwnTemplates()
    {
        string text = ReadTheme();

        string style = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentPaneControlStyle\"",
            "<Setter Property=\"ItemTemplate\">");

        Assert.Multiple(() =>
        {
            // Меню списка документов рисовали шаблоны MaterialDesign (Padding 24,0,24,0 у пункта):
            // текст уезжал вправо на десятки пикселей. Теперь меню и пункты — на шаблонах темы.
            Assert.That(style, Does.Contain("Style=\"{StaticResource AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle}\""),
                "меню списка документов должно брать стиль темы (у MaterialDesign пункт имеет Padding 24 px слева)");
            Assert.That(style, Does.Contain("ItemContainerStyle=\"{StaticResource AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle}\""),
                "пункты меню должны брать стиль темы, а не неявный MenuItem MaterialDesign");
        });

        string itemStyle = Segment(text,
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle\"",
            "</Style>");

        Assert.Multiple(() =>
        {
            Assert.That(itemStyle, Does.Contain("Margin=\"{TemplateBinding Padding}\""),
                "отступ подписи пункта задаётся Padding пункта (иначе цифра в тесте ниже ничего не значит)");
            Assert.That(itemStyle, Does.Contain("ContentSource=\"Header\""),
                "подпись пункта приходит из Header (HeaderTemplate ставит панель документов)");
            Assert.That(itemStyle, Does.Contain("{DynamicResource AvalonDock_Hover}"),
                "hover пункта должен брать AvalonDock_Hover");
            Assert.That(itemStyle, Does.Contain("{DynamicResource AvalonDock_ForegroundMuted}"),
                "недоступный пункт — AvalonDock_ForegroundMuted");
        });
    }

    [Test]
    public void ThemeXaml_DocumentPaneMenuTextStartsAtStudioMenuInset()
    {
        ResourceDictionary dictionary = LoadThemeDictionary();

        var menuStyle = dictionary["AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle"] as Style;
        var itemStyle = dictionary["AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle"] as Style;

        Assert.That(menuStyle, Is.Not.Null, "в теме нет стиля меню списка документов");
        Assert.That(itemStyle, Is.Not.Null, "в теме нет стиля пункта меню списка документов");

        double inset = ThicknessSetterOf(menuStyle, Control.BorderThicknessProperty).Left
                       + ThicknessSetterOf(menuStyle, Control.PaddingProperty).Left
                       + ThicknessSetterOf(itemStyle, Control.PaddingProperty).Left;

        Assert.That(inset, Is.EqualTo(StudioMenuTextInset),
            "текст пункта обязан начинаться на отступе эталона от внешней кромки меню "
            + "(1 px рамки + 4 px padding панели + 20 px padding пункта)");
    }

    [Test]
    public void DocumentPaneMenu_TextStartsAtStudioMenuInset()
    {
        // Материализация: цифры выше относятся к сеттерам, а этот тест проверяет саму раскладку —
        // кромку рамки меню против левого края подписи пункта.
        ResourceDictionary dictionary = LoadThemeDictionary();
        var menuStyle = dictionary["AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle"] as Style;
        var itemStyle = dictionary["AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle"] as Style;

        var menu = new AvalonDock.Controls.ContextMenuEx { Style = menuStyle };
        if (itemStyle != null)
        {
            menu.ItemContainerStyle = itemStyle;
        }

        foreach (string key in new[]
                 {
                     "AvalonDock_Surface",
                     "AvalonDock_Foreground",
                     "AvalonDock_ForegroundMuted",
                     "AvalonDock_SeparatorStrong",
                     "AvalonDock_Hover",
                     "AvalonDock_Selection"
                 })
        {
            menu.Resources[key] = FrozenBrush(Color.FromRgb(0x20, 0x20, 0x20));
        // Шрифт — отдельный ключ (не кисть): значение берётся у студии, как и в рантайме.
        menu.Resources["Studio.FontFamily"] = StudioFonts.UiFont;

        }

        _ = menu.Items.Add("Activity.xaml");

        menu.Measure(new Size(320, 200));
        menu.Arrange(new Rect(0, 0, 320, 200));

        Border menuBorder = XamlHelper.FindVisualChildren<Border>(menu)
            .FirstOrDefault(candidate => candidate.Name == AvalonDockMenuBorderPartName);
        TextBlock caption = XamlHelper.FindVisualChildren<TextBlock>(menu).FirstOrDefault();

        Assert.That(menuBorder, Is.Not.Null, "в шаблоне меню нет Border с именем " + AvalonDockMenuBorderPartName);
        Assert.That(caption, Is.Not.Null, "в пункте меню нет подписи");

        Point captionOrigin = caption.TransformToAncestor(menuBorder).Transform(new Point(0, 0));

        Assert.That(captionOrigin.X, Is.EqualTo(StudioMenuTextInset).Within(0.5d),
            "текст пункта должен начинаться на отступе эталона от внешней кромки меню");
    }

    /// <summary>
    /// Этап 7 плана «единый стиль меню»: меню списка документов и его пункты — той же геометрии и цвета,
    /// что эталон студии (<see cref="StudioMenuTheme"/>, замеры снимка контекстного меню WF-дизайнера):
    /// радиус панели 6, padding панели 4, пункт 20/6 (12 px пункта + 8 px пустой колонки иконки),
    /// скругление подложки пункта 4, hover <c>Hover</c>, недоступный пункт <c>ForegroundMuted</c>.
    /// </summary>
    [Test]
    public void DocumentPaneMenu_GeometryMatchesStudioMenu()
    {
        ResourceDictionary dictionary = LoadThemeDictionary();

        var menuStyle = dictionary["AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle"] as Style;
        var itemStyle = dictionary["AvalonDock_ThemeMetro_DocumentPaneMenuItemStyle"] as Style;

        Assert.That(menuStyle, Is.Not.Null, "в теме нет стиля меню списка документов");
        Assert.That(itemStyle, Is.Not.Null, "в теме нет стиля пункта меню списка документов");

        // Сеттеры против констант эталона: цифры в XAML и в шаблоне меню студии не разъезжаются.
        Thickness itemPadding = ThicknessSetterOf(itemStyle, Control.PaddingProperty);

        var menu = new AvalonDock.Controls.ContextMenuEx { Style = menuStyle, ItemContainerStyle = itemStyle };

        foreach (string key in new[]
                 {
                     "AvalonDock_Surface",
                     "AvalonDock_Foreground",
                     "AvalonDock_ForegroundMuted",
                     "AvalonDock_SeparatorStrong",
                     "AvalonDock_Hover",
                     "AvalonDock_Selection"
                 })
        {
            menu.Resources[key] = FrozenBrush(Color.FromRgb(0x20, 0x20, 0x20));
        }

        // Шрифт — отдельный ключ (не кисть): значение берётся у студии, как и в рантайме.
        menu.Resources["Studio.FontFamily"] = StudioFonts.UiFont;

        _ = menu.Items.Add("Activity.xaml");

        menu.Measure(new Size(320, 200));
        menu.Arrange(new Rect(0, 0, 320, 200));

        Border menuBorder = XamlHelper.FindVisualChildren<Border>(menu)
            .FirstOrDefault(candidate => candidate.Name == AvalonDockMenuBorderPartName);
        Border itemBorder = XamlHelper.FindVisualChildren<Border>(menu)
            .FirstOrDefault(candidate => candidate.Name == "ItemBorder");

        Assert.That(menuBorder, Is.Not.Null, "в шаблоне меню нет Border с именем " + AvalonDockMenuBorderPartName);
        Assert.That(itemBorder, Is.Not.Null, "в шаблоне пункта нет Border с именем ItemBorder");

        Assert.Multiple(() =>
        {
            Assert.That(menuBorder.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.MenuCornerRadius)),
                "скругление панели меню должно совпадать с эталоном (6)");
            Assert.That(menuBorder.Padding, Is.EqualTo(new Thickness(StudioMenuTheme.MenuPadding)),
                "padding панели меню (4) обязан доезжать до содержимого: рамка отдаёт его через TemplateBinding");
            Assert.That(itemBorder.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.ItemCornerRadius)),
                "скругление подложки пункта должно совпадать с эталоном (4)");
            Assert.That(itemPadding, Is.EqualTo(new Thickness(
                    StudioMenuTheme.ItemPaddingHorizontal + StudioMenuIconColumnGap,
                    StudioMenuTheme.ItemPaddingVertical,
                    StudioMenuTheme.ItemPaddingHorizontal,
                    StudioMenuTheme.ItemPaddingVertical)),
                "padding пункта: 20 px слева (12 px пункта + 8 px пустая колонка иконки), 6 px по вертикали");
        });

        // Цвета — те же ключи, что у остальных меню студии (кисти AvalonDock_* пишет
        // AppSettings.ReapplyDockManagerResources из токенов палитры).
        string menuText = Segment(ReadTheme(),
            "<Style x:Key=\"AvalonDock_ThemeMetro_DocumentPaneContextMenuStyle\"",
            "</Style>");

        Assert.Multiple(() =>
        {
            Assert.That(menuText, Does.Contain("Value=\"{DynamicResource AvalonDock_Surface}\""),
                "поверхность меню — Surface палитры");
            Assert.That(menuText, Does.Contain("Value=\"{DynamicResource AvalonDock_SeparatorStrong}\""),
                "рамка меню — hairline SeparatorStrong палитры");
            Assert.That(menuText, Does.Contain("Value=\"{DynamicResource AvalonDock_Foreground}\""),
                "текст меню — Foreground палитры");
        });
    }

    /// <summary>Значение <see cref="Thickness"/> из сеттера стиля.</summary>
    private static Thickness ThicknessSetterOf(Style style, DependencyProperty property)
    {
        Setter setter = style.Setters.OfType<Setter>().FirstOrDefault(candidate => candidate.Property == property);

        Assert.That(setter, Is.Not.Null, $"в стиле {style.TargetType.Name} не задан {property.Name}");
        return (Thickness)setter.Value;
    }



    /// <summary>Загружает словарь темы (тот же разбор, что и при старте студии).</summary>
    private static ResourceDictionary LoadThemeDictionary()
    {
        return (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(ReadTheme());
    }

    /// <summary>Достаёт стиль контейнера вкладки из стиля панели документов.</summary>
    private static Style DocumentTabContainerStyle(ResourceDictionary dictionary)
    {
        var paneStyle = dictionary["AvalonDock_ThemeMetro_DocumentPaneControlStyle"] as Style;
        Assert.That(paneStyle, Is.Not.Null, "в теме нет стиля панели документов");

        Style tabStyle = paneStyle.Setters
            .OfType<Setter>()
            .Where(setter => setter.Property == ItemsControl.ItemContainerStyleProperty)
            .Select(setter => setter.Value)
            .OfType<Style>()
            .FirstOrDefault();

        Assert.That(tabStyle, Is.Not.Null, "у панели документов нет ItemContainerStyle — вкладки не темизируются");
        return tabStyle;
    }

    /// <summary>
    /// Материализует вкладку документа и возвращает Border шаблона: так проверяется, что состояния
    /// действительно рисуются кистями палитры, а не просто объявлены в XAML.
    /// </summary>
    private static Border BuildTabBorder(
        Style tabStyle,
        Color baseColor,
        Color hoverColor,
        Color activeColor,
        Color separatorColor,
        bool isSelected)
    {
        var tab = new TabItem
        {
            Style = tabStyle,
            Header = "document",
            IsSelected = isSelected
        };

        // Кисти, которые в студии пишет AppSettings.ReapplyDockManagerResources.
        tab.Resources["AvalonDock_Base"] = FrozenBrush(baseColor);
        tab.Resources["AvalonDock_Hover"] = FrozenBrush(hoverColor);
        tab.Resources["AvalonDock_Active"] = FrozenBrush(activeColor);
        tab.Resources["AvalonDock_Separator"] = FrozenBrush(separatorColor);

        tab.ApplyTemplate();
        tab.Measure(new Size(200, 30));
        tab.Arrange(new Rect(0, 0, 200, 30));

        Border border = XamlHelper.FindVisualChildren<Border>(tab)
            .FirstOrDefault(candidate => candidate.Name == "TabBorder");

        Assert.That(border, Is.Not.Null, "в шаблоне вкладки документа нет Border с именем TabBorder");
        return border;
    }

    private static SolidColorBrush FrozenBrush(Color color)
    {
        SolidColorBrush brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color ColorOf(Brush brush)
    {
        Assert.That(brush, Is.Not.Null, "кисть не задана — состояние вкладки не применилось");
        return ((SolidColorBrush)brush).Color;
    }

    /// <summary>
    /// Вырезает фрагмент темы между двумя маркерами: тема — 2000+ строк, сквозные регексы по всему файлу
    /// ловят чужие стили и дают ложные падения.
    /// </summary>
    private static string Segment(string text, string from, string to)
    {
        int start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"в теме не найден маркер: {from}");

        int end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.That(end, Is.GreaterThan(start), $"в теме не найден маркер: {to} после {from}");

        return text.Substring(start, end - start);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AiRpa.sln")))
        {
            directory = directory.Parent;
        }

        Assert.That(directory, Is.Not.Null, "не найден корень репозитория (AiRpa.sln)");
        return directory.FullName;
    }
}
