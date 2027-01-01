using System.Windows;
using System.Windows.Media;
using RPA.Helpers;
using Agent.Core.Models;
using RPA.Shared.Models;

namespace AiRpaStudio.Tests;

/// <summary>
/// Этап 1 плана (docs\Vs2026_Theme_Plan.md, §2 и §8 п.1): единая палитра студии.
/// Проверяет, что токены заданы, монохромны, различаются только яркостью, что тем две
/// и что тема определяется по яркости фона.
/// </summary>
[Apartment(ApartmentState.STA)]
public class StudioPaletteTests
{
    private static readonly double[] RadiusOrder = { StudioPalette.TabCornerRadius, StudioPalette.ButtonCornerRadius };

    [Test]
    public void BothThemes_DefineEveryToken()
    {
        foreach (StudioThemeColors palette in new[] { StudioPalette.Dark, StudioPalette.Light })
        {
            string theme = palette.IsDark ? "dark" : "light";

            foreach (string token in StudioPalette.TokenNames)
            {
                Assert.That(palette.TryGet(token, out Color color), Is.True, $"{theme}: не задан токен {token}");
                Assert.That(color.A, Is.GreaterThan((byte)0), $"{theme}: токен {token} полностью прозрачный");
            }

            Assert.That(palette.Tokens.Count, Is.EqualTo(StudioPalette.TokenNames.Count),
                $"{theme}: в палитре лишние или недостающие токены");
            Assert.That(palette.Tokens.Keys, Is.EquivalentTo(StudioPalette.TokenNames));
        }
    }

    [Test]
    public void DarkTheme_BackgroundTokensAreDark()
    {
        foreach (string token in StudioPalette.NeutralTokenNames)
        {
            Color color = StudioPalette.Dark.Get(token);
            Assert.That(StudioPalette.Luminance(color), Is.LessThan(0.5), $"dark: токен {token} должен быть тёмным");
        }

        foreach (string token in StudioPalette.ChromeTokenNames)
        {
            Color color = StudioPalette.Dark.Get(token);
            Assert.That(StudioPalette.Luminance(color), Is.LessThan(0.5), $"dark: токен шапки {token} должен быть тёмным");
        }
    }

    [Test]
    public void LightTheme_BackgroundTokensAreLight()
    {
        foreach (string token in StudioPalette.NeutralTokenNames)
        {
            Color color = StudioPalette.Light.Get(token);
            Assert.That(StudioPalette.Luminance(color), Is.GreaterThan(0.5), $"light: токен {token} должен быть светлым");
        }

        foreach (string token in StudioPalette.ChromeTokenNames)
        {
            Color color = StudioPalette.Light.Get(token);
            Assert.That(StudioPalette.Luminance(color), Is.GreaterThan(0.5), $"light: токен шапки {token} должен быть светлым");
        }
    }

    [Test]
    public void HeaderStripTokens_FollowTheMockup()
    {
        // макет2.jpg (2720x1530, снято попиксельно): полоса заголовка #202020, строка меню #1F2229
        // (холодный серый), блок кнопок #1B1C21, линии #383C44/#393C45.
        Assert.Multiple(() =>
        {
            Assert.That(StudioPalette.Dark.TitleBarStrip, Is.EqualTo(Color.FromRgb(0x20, 0x20, 0x20)),
                "фон полосы заголовка — как в макете");
            Assert.That(StudioPalette.Dark.MenuStrip, Is.EqualTo(Color.FromRgb(0x1F, 0x22, 0x29)),
                "фон строки меню — как в макете");
            Assert.That(StudioPalette.Dark.ToolbarStrip, Is.EqualTo(Color.FromRgb(0x1B, 0x1C, 0x21)),
                "фон блока кнопок — как в макете");
        });

        // Блок кнопок темнее строки меню (в макете это две разные полосы) и совпадает с плитой панели:
        // в макете поверхность (#1B1C21) — самая тёмная из «плит», а шапка (#202020, #1F2229) светлее её.
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.ToolbarStrip),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Dark.MenuStrip)),
            "блок кнопок в макете темнее строки меню");
        Assert.That(StudioPalette.Dark.ToolbarStrip, Is.EqualTo(StudioPalette.Dark.Surface),
            "блок кнопок и плита панели в макете одного тона (#1B1C21)");
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.TitleBarStrip),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Dark.MenuStrip)),
            "полоса заголовка в макете темнее строки меню");
    }

    [Test]
    public void DockPanelTokens_FollowTheMockup()
    {
        // макет2.jpg (2720x1530, снято попиксельно): подложка под панелями #141519, плита панели
        // #1B1C21, полоса заголовка панели #272A33, полоса вкладок #191C22, активная вкладка #383E4C.
        Assert.Multiple(() =>
        {
            Assert.That(StudioPalette.Dark.Surface, Is.EqualTo(Color.FromRgb(0x1B, 0x1C, 0x21)),
                "плита панели — как в макете");
            Assert.That(StudioPalette.Dark.DockBackdrop, Is.EqualTo(Color.FromRgb(0x14, 0x15, 0x19)),
                "подложка под панелями — как в макете");
            Assert.That(StudioPalette.Dark.DockPanelHeader, Is.EqualTo(Color.FromRgb(0x27, 0x2A, 0x33)),
                "полоса заголовка панели — как в макете");
            Assert.That(StudioPalette.Dark.DockTabStrip, Is.EqualTo(Color.FromRgb(0x19, 0x1C, 0x22)),
                "полоса вкладок панели — как в макете");
            Assert.That(StudioPalette.Dark.DockTabActive, Is.EqualTo(Color.FromRgb(0x38, 0x3E, 0x4C)),
                "активная вкладка панели — как в макете");
        });

        // Порядок яркостей по макету: подложка < плита панели < полоса заголовка.
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.DockBackdrop),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Dark.Surface)),
            "подложка в макете темнее плиты панели");
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.Surface),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Dark.DockPanelHeader)),
            "полоса заголовка в макете светлее плиты панели");
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.DockTabActive),
            Is.GreaterThan(StudioPalette.Luminance(StudioPalette.Dark.DockTabStrip)),
            "активная вкладка в макете светлее полосы вкладок");

        // Единственный «цветной» фон палитры кроме кнопки закрытия: холодная пилюля активной вкладки.
        Assert.That(StudioPalette.Chroma(StudioPalette.Dark.DockTabActive), Is.LessThanOrEqualTo(20),
            "холодный сдвиг активной вкладки — как снято с макета (chroma ≈ 20)");
    }
    [Test]
    public void MenuSeparator_IsBrighterLineWithMockupValue()
    {
        // Эталон меню WF-дизайнера (снимок «Безымянный2.png», 1:1): линия-разделитель пунктов #757575 —
        // светлее обычного hairline зон (Separator #373737), но темнее текста пункта (Foreground #F1F1F1).
        Assert.Multiple(() =>
        {
            Assert.That(StudioPalette.Dark.MenuSeparator, Is.EqualTo(Color.FromRgb(0x75, 0x75, 0x75)),
                "линия разделителя меню в тёмной теме — как в эталоне (#757575)");
            Assert.That(StudioPalette.Light.MenuSeparator, Is.EqualTo(Color.FromRgb(0xE0, 0xE0, 0xE0)),
                "линия разделителя меню в светлой теме — #E0E0E0");
            Assert.That(StudioPalette.Chroma(StudioPalette.Dark.MenuSeparator), Is.Zero,
                "линия меню тёмной темы нейтральна (chroma 0)");
            Assert.That(StudioPalette.Chroma(StudioPalette.Light.MenuSeparator), Is.Zero,
                "линия меню светлой темы нейтральна (chroma 0)");
        });

        // Токен отдельный: им красится только линия меню, а не волосяные линии зон.
        Assert.That(StudioPalette.Dark.MenuSeparator, Is.Not.EqualTo(StudioPalette.Dark.Separator),
            "линия меню — отдельный токен, а не Separator");
        Assert.That(StudioPalette.Light.MenuSeparator, Is.Not.EqualTo(StudioPalette.Light.Separator),
            "в светлой теме линия меню тоже отдельный токен");

        // Тёмная тема: светлее поверхности меню (#1B1C21) и темнее текста (#F1F1F1).
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.MenuSeparator),
            Is.GreaterThan(StudioPalette.Luminance(StudioPalette.Dark.Surface)),
            "в тёмной теме линия меню светлее поверхности");
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.MenuSeparator),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Dark.Foreground)),
            "в тёмной теме линия меню темнее текста");

        // Светлая тема: порядок обратный — линия темнее поверхности и светлее текста.
        Assert.That(StudioPalette.Luminance(StudioPalette.Light.MenuSeparator),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Light.Surface)),
            "в светлой теме линия меню темнее поверхности");
        Assert.That(StudioPalette.Luminance(StudioPalette.Light.MenuSeparator),
            Is.GreaterThan(StudioPalette.Luminance(StudioPalette.Light.Foreground)),
            "в светлой теме линия меню светлее текста");
    }



    [Test]
    public void StateTokens_AreMonochrome()
    {
        foreach (StudioThemeColors palette in new[] { StudioPalette.Dark, StudioPalette.Light })
        {
            string theme = palette.IsDark ? "dark" : "light";

            foreach (string token in StudioPalette.NeutralTokenNames)
            {
                int chroma = StudioPalette.Chroma(palette.Get(token));
                Assert.That(chroma, Is.LessThanOrEqualTo(6),
                    $"{theme}: токен {token} должен быть серым без цветного сдвига (chroma {chroma})");
            }

            // Токены шапки: макет задаёт полосе меню холодный серый (#1F2229, chroma 10) — это chrome,
            // а не акцент, поэтому допуск как у текстовых токенов.
            foreach (string token in StudioPalette.ChromeTokenNames)
            {
                int chroma = StudioPalette.Chroma(palette.Get(token));
                Assert.That(chroma, Is.LessThanOrEqualTo(12),
                    $"{theme}: токен шапки {token} имеет слишком заметный цветной сдвиг (chroma {chroma})");
            }

            foreach (string token in StudioPalette.TextTokenNames)
            {
                int chroma = StudioPalette.Chroma(palette.Get(token));
                Assert.That(chroma, Is.LessThanOrEqualTo(12),
                    $"{theme}: токен {token} имеет слишком заметный цветной сдвиг (chroma {chroma})");
            }
        }
    }

    [Test]
    public void DarkTheme_StatesGrowInLuminance_WithoutAccent()
    {
        StudioThemeColors palette = StudioPalette.Dark;

        Assert.That(StudioPalette.Luminance(palette.Surface), Is.LessThan(StudioPalette.Luminance(palette.SurfaceAlt)));
        Assert.That(StudioPalette.Luminance(palette.SurfaceAlt), Is.LessThan(StudioPalette.Luminance(palette.Hover)));
        Assert.That(StudioPalette.Luminance(palette.Hover), Is.LessThan(StudioPalette.Luminance(palette.TabActive)),
            "активная вкладка светлее hover, но темнее Selected");
        Assert.That(StudioPalette.Luminance(palette.TabActive), Is.LessThan(StudioPalette.Luminance(palette.Selected)));
        Assert.That(StudioPalette.Luminance(palette.Foreground), Is.GreaterThan(StudioPalette.Luminance(palette.Selected)));
    }

    [Test]
    public void LightTheme_StatesGoDownInLuminance_WithoutAccent()
    {
        StudioThemeColors palette = StudioPalette.Light;

        Assert.That(StudioPalette.Luminance(palette.Surface), Is.GreaterThan(StudioPalette.Luminance(palette.SurfaceAlt)));
        Assert.That(StudioPalette.Luminance(palette.SurfaceAlt), Is.GreaterThan(StudioPalette.Luminance(palette.Hover)));
        Assert.That(StudioPalette.Luminance(palette.Surface), Is.GreaterThanOrEqualTo(StudioPalette.Luminance(palette.TabActive)));
        Assert.That(StudioPalette.Luminance(palette.TabActive), Is.GreaterThan(StudioPalette.Luminance(palette.SurfaceAlt)),
            "в светлой теме активная вкладка светлее неактивной");
        Assert.That(StudioPalette.Luminance(palette.Hover), Is.GreaterThan(StudioPalette.Luminance(palette.Selected)));
        Assert.That(StudioPalette.Luminance(palette.Foreground), Is.LessThan(StudioPalette.Luminance(palette.Selected)));
    }

    [Test]
    public void BothThemes_KeepSingleSurfaceForEveryZone()
    {
        // Правило одного фона: заголовки, панели, вкладки и поверхность дизайнера берут тот же Surface.
        Assert.That(StudioPalette.Dark.OverlayStroke, Is.EqualTo(StudioPalette.Dark.SeparatorStrong));
        Assert.That(StudioPalette.Light.OverlayStroke, Is.EqualTo(StudioPalette.Light.SeparatorStrong));

        Color darkOverlay = StudioPalette.Dark.OverlayFill;
        Assert.That(darkOverlay.A, Is.EqualTo(StudioPalette.OverlayFillAlpha), "заливка оверлея — Surface @15%");
        Assert.That(darkOverlay.R, Is.EqualTo(StudioPalette.Dark.Surface.R));
        Assert.That(darkOverlay.G, Is.EqualTo(StudioPalette.Dark.Surface.G));
        Assert.That(darkOverlay.B, Is.EqualTo(StudioPalette.Dark.Surface.B));
    }

    [Test]
    public void CloseHover_IsTheOnlyNonNeutralColor()
    {
        foreach (StudioThemeColors palette in new[] { StudioPalette.Dark, StudioPalette.Light })
        {
            Assert.That(palette.CloseHoverBackground, Is.EqualTo(Color.FromRgb(0xE8, 0x11, 0x23)));
            Assert.That(palette.CloseHoverForeground, Is.EqualTo(Colors.White));
        }
    }

    [Test]
    public void CornerRadii_FollowTheDesignRules()
    {
        Assert.That(StudioPalette.WindowCornerRadius, Is.EqualTo(8d));
        Assert.That(StudioPalette.TabCornerRadius, Is.EqualTo(4d));
        Assert.That(StudioPalette.ButtonCornerRadius, Is.EqualTo(4d));
        Assert.That(StudioPalette.MenuCornerRadius, Is.EqualTo(6d));
        Assert.That(RadiusOrder, Has.All.LessThan(StudioPalette.WindowCornerRadius));

        // Док-панели (макет2): угол плиты ≈4 px снимка ≈ 3 DIP, зазор между панелями ≈8 px ≈ 6 DIP.
        Assert.That(StudioPalette.PanelCornerRadius, Is.EqualTo(3d));
        Assert.That(StudioPalette.DockGap, Is.EqualTo(6d));
    }

    [Test]
    public void For_ReturnsPaletteByTheme()
    {
        Assert.That(StudioPalette.For(StudioTheme.Dark), Is.SameAs(StudioPalette.Dark));
        Assert.That(StudioPalette.For(StudioTheme.Light), Is.SameAs(StudioPalette.Light));
        Assert.That(StudioPalette.Dark.Theme, Is.EqualTo(StudioTheme.Dark),
            "палитра обязана знать свою тему: иначе проходы темизации не найдут противоположную");
        Assert.That(StudioPalette.Light.Theme, Is.EqualTo(StudioTheme.Light));
    }

    [Test]
    public void DetectDark_UsesBackgroundLuminance()
    {
        Assert.That(StudioPalette.DetectDark(DictionaryWithBackground(Color.FromRgb(0x1E, 0x1E, 0x1E))), Is.True);
        Assert.That(StudioPalette.DetectDark(DictionaryWithBackground(Color.FromRgb(0xFF, 0xFF, 0xFF))), Is.False);
        Assert.That(StudioPalette.DetectDark(DictionaryWithBackground(Color.FromRgb(0x2D, 0x2D, 0x30))), Is.True);
        Assert.That(StudioPalette.DetectDark(DictionaryWithBackground(Color.FromRgb(0xF3, 0xF3, 0xF3))), Is.False);
    }

    [Test]
    public void DetectDark_WithoutPalette_FallsBackToDarkTheme()
    {
        Assert.That(StudioPalette.DetectDark(new ResourceDictionary()), Is.True, "по умолчанию студия стартует в dark");
        Assert.That(StudioPalette.DetectDark(null), Is.True);
        Assert.That(StudioPalette.DetectTheme(null), Is.EqualTo(StudioTheme.Dark));
    }

    [Test]
    public void Get_UnknownToken_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StudioPalette.Dark.Get("NoSuchToken"));
        Assert.That(StudioPalette.Dark.TryGet("NoSuchToken", out _), Is.False);
    }

    [Test]
    public void EmptyDesignerTokens_FollowTheMockup()
    {
        // макет2.jpg (2720x1530, §1 плана AiRpaStudio\Docs\Designer_EmptyState_Plan.md): полотно
        // пустой панели документов #141519, линии клеточки — пик 37-40 на фоне 19-20, то есть #26272E.
        Assert.Multiple(() =>
        {
            Assert.That(StudioPalette.Dark.EmptyDesignerCanvas, Is.EqualTo(Color.FromRgb(0x14, 0x15, 0x19)),
                "полотно заглушки — как в макете (#141519)");
            Assert.That(StudioPalette.Dark.EmptyDesignerGridLine, Is.EqualTo(Color.FromRgb(0x26, 0x27, 0x2E)),
                "линия клеточки — как в макете (#26272E)");
        });

        // Порядок яркостей: полотно темнее линии, линия не ярче усиленного hairline — сетка
        // читается, но остаётся фоном и не спорит с содержимым панели.
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.EmptyDesignerCanvas),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Dark.EmptyDesignerGridLine)),
            "линия клеточки светлее полотна");
        Assert.That(StudioPalette.Luminance(StudioPalette.Dark.EmptyDesignerGridLine),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Dark.SeparatorStrong)),
            "линия клеточки не ярче усиленного hairline: сетка остаётся фоном, а не содержимым");
        Assert.That(StudioPalette.Dark.EmptyDesignerCanvas, Is.EqualTo(StudioPalette.Dark.DockBackdrop),
            "полотно заглушки совпадает с подложкой под панелями макета");

        // Светлая тема: полотно светлое, линия темнее него.
        Assert.That(StudioPalette.Luminance(StudioPalette.Light.EmptyDesignerCanvas), Is.GreaterThan(0.5),
            "в светлой теме полотно светлое");
        Assert.That(StudioPalette.Luminance(StudioPalette.Light.EmptyDesignerGridLine),
            Is.LessThan(StudioPalette.Luminance(StudioPalette.Light.EmptyDesignerCanvas)),
            "в светлой теме линия темнее полотна");

        // Шаг и толщина сетки — константы геометрии, а не цветовые токены.
        Assert.That(StudioPalette.EmptyDesignerGridCell, Is.EqualTo(46d),
            "шаг клеточки: 45.6 DIP макета округлены до ровного 46");
        Assert.That(StudioPalette.EmptyDesignerGridThickness, Is.EqualTo(1d));
    }

    private static ResourceDictionary DictionaryWithBackground(Color background)
    {
        return new ResourceDictionary
        {
            ["MaterialDesign.Brush.Background"] = new SolidColorBrush(background)
        };
    }
}
