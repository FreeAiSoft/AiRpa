using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using RPA.Helpers;
using Agent.Core.Models;
using RPA.Shared.Models;

namespace AiRpaStudio.Tests;

/// <summary>
/// Регрессионные тесты на алиасы Studio.*: в словарь должны попадать реальные Brush,
/// иначе WPF падает с
/// XamlParseException: "System.Windows.ResourceReferenceExpression" не является допустимым
/// значением для свойства "Foreground" (StyleHelper.ApplyStyleOrTemplateValue).
/// </summary>
[Apartment(ApartmentState.STA)]
public class StudioBrushesTests
{
    [Test]
    public void AliasKeys_AreDeclared()
    {
        Assert.That(StudioBrushes.AliasKeys, Is.Not.Empty);
        Assert.That(StudioBrushes.AliasKeys, Is.Unique);
        Assert.That(StudioBrushes.AliasKeys, Has.All.StartsWith("Studio."));
    }

    [Test]
    public void Apply_FillsEveryAliasWithFrozenSolidBrush()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));

        foreach (string key in StudioBrushes.AliasKeys)
        {
            Assert.That(target.Contains(key), Is.True, $"не заполнен алиас {key}");
            Assert.That(target[key], Is.InstanceOf<SolidColorBrush>(), $"алиас {key} должен быть SolidColorBrush");
            Assert.That(((Brush)target[key]).IsFrozen, Is.True, $"алиас {key} должен быть заморожен");
        }
    }

    [Test]
    public void Apply_StoresNoDeferredResourceReferences()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));

        foreach (object key in target.Keys)
        {
            object value = target[key];
            Assert.That(value, Is.Not.InstanceOf<MarkupExtension>(), $"{key} содержит markup extension");
            Assert.That(value.GetType().FullName, Does.Not.Contain("ResourceReference"),
                $"{key} содержит отложенную ссылку на ресурс — это и есть причина XamlParseException");
        }
    }

    [Test]
    public void Apply_FillsSystemBrushesUsedByNativeWfControls()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));

        foreach (object key in StudioBrushes.SystemBrushKeys)
        {
            Assert.That(target.Contains(key), Is.True, $"не заполнена системная кисть {key}");
            Assert.That(target[key], Is.InstanceOf<Brush>(), $"системная кисть {key} должна быть Brush");
        }

        Assert.That(target.Contains(SystemColors.MenuTextBrushKey), Is.True);
    }

    [Test]
    public void Apply_SystemBrushGradationsFollowPalette()
    {
        // Шаблоны Aero2 рисуют chrome системными градациями (ControlLight/ControlDark/ScrollBar/…):
        // раньше в тёмной теме из-за них появлялись светлые плашки (заголовок категории панели «Активности»).
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));

        foreach (object key in StudioBrushes.SystemBrushKeys)
        {
            Color colour = ((SolidColorBrush)target[key]).Color;

            if (key == SystemColors.InfoBrushKey)
            {
                Assert.That(colour, Is.EqualTo(StudioPalette.Dark.SurfaceAlt), "фон подсказки — поверхность палитры");
                continue;
            }

            Assert.That(colour, Is.AnyOf(
                    StudioPalette.Dark.Surface,
                    StudioPalette.Dark.SurfaceAlt,
                    StudioPalette.Dark.Separator,
                    StudioPalette.Dark.SeparatorStrong,
                    StudioPalette.Dark.Foreground,
                    StudioPalette.Dark.ForegroundMuted,
                    StudioPalette.Dark.Selected),
                $"системная кисть {key} взяла цвет вне палитры ({colour}) — в тёмной теме это светлая плашка");
        }
    }

    [Test]
    public void Apply_ReplacesExistingBrushes_SoThemeSwitchTakesEffect()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Light));
        Color before = ((SolidColorBrush)target[StudioBrushes.MenuBackgroundKey]).Color;

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));
        Color after = ((SolidColorBrush)target[StudioBrushes.MenuBackgroundKey]).Color;

        Assert.That(after, Is.Not.EqualTo(before));
        Assert.That(after, Is.EqualTo(StudioPalette.Dark.MenuStrip)); // значение берётся из единой палитры
    }

    [Test]
    public void Apply_WithoutSource_UsesFallbacks()
    {
        var target = new ResourceDictionary();

        StudioBrushes.Apply(target);

        foreach (string key in StudioBrushes.AliasKeys)
        {
            Assert.That(target.Contains(key), Is.True, $"не заполнен алиас {key}");
            Assert.That(target[key], Is.InstanceOf<SolidColorBrush>(), $"алиас {key} должен быть SolidColorBrush");
        }
    }

    [Test]
    public void Apply_NullTarget_DoesNotThrow()
    {
        Assert.DoesNotThrow(() => StudioBrushes.ApplyPalette(null, StudioPalette.For(StudioTheme.Dark)));
    }

    [Test]
    public void Sources_DeclareNoDynamicResourceDictionaryEntries()
    {
        string repositoryRoot = FindRepositoryRoot();
        string studioRoot = Path.Combine(repositoryRoot, "AiRpaStudio");

        List<string> offenders = Directory
            .EnumerateFiles(studioRoot, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(path => File.ReadAllLines(path)
                .Select((line, index) => new { path, line, number = index + 1 }))
            .Where(entry => entry.line.Contains("<DynamicResource"))
            .Select(entry => $"{entry.path}:{entry.number}")
            .ToList();

        Assert.That(offenders, Is.Empty,
            "В ResourceDictionary нельзя объявлять <DynamicResource x:Key=.../>: в словарь попадает " +
            "ResourceReferenceExpression, и WPF падает с XamlParseException на Style-сеттерах.");
    }

    [Test]
    public void Apply_UsesStudioPalette_NotMaterialDesignAccent()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));

        StudioThemeColors palette = StudioPalette.Dark;

        // Правило одного фона: фон окна — Surface.
        Assert.That(ColorOf(target, StudioBrushes.WindowBackgroundKey), Is.EqualTo(palette.Surface));

        // Шапка по макету: у каждой полосы свой токен (значения — StudioPaletteTests).
        Assert.That(ColorOf(target, StudioBrushes.TitleBarBackgroundKey), Is.EqualTo(palette.TitleBarStrip));
        Assert.That(ColorOf(target, StudioBrushes.MenuBackgroundKey), Is.EqualTo(palette.MenuStrip));
        Assert.That(ColorOf(target, StudioBrushes.ToolbarBackgroundKey), Is.EqualTo(palette.ToolbarStrip));
        Assert.That(ColorOf(target, StudioBrushes.MenuBackgroundKey),
            Is.Not.EqualTo(ColorOf(target, StudioBrushes.ToolbarBackgroundKey)),
            "строка меню и блок кнопок — разные полосы шапки макета");

        Assert.That(ColorOf(target, StudioBrushes.ToolbarBorderKey), Is.EqualTo(palette.Separator));
        Assert.That(ColorOf(target, StudioBrushes.ToolbarHoverBackgroundKey), Is.EqualTo(palette.Hover));
        Assert.That(ColorOf(target, StudioBrushes.ToolbarPressedBackgroundKey), Is.EqualTo(palette.Selected));
        Assert.That(ColorOf(target, StudioBrushes.ToolbarCheckedBackgroundKey), Is.EqualTo(palette.Selected));
        Assert.That(ColorOf(target, StudioBrushes.MenuForegroundKey), Is.EqualTo(palette.Foreground));

        // Акцент MaterialDesign (DeepPurple #673AB7) не должен просачиваться ни в один алиас.
        Color accent = Color.FromRgb(0x67, 0x3A, 0xB7);
        foreach (string key in StudioBrushes.AliasKeys)
        {
            Assert.That(ColorOf(target, key), Is.Not.EqualTo(accent), $"алиас {key} взял акцент MaterialDesign");
        }

        // Красный остаётся только у кнопки закрытия, все прочие алиасы нейтральны.
        Assert.That(ColorOf(target, StudioBrushes.CloseHoverBackgroundKey), Is.EqualTo(palette.CloseHoverBackground));
        foreach (string key in StudioBrushes.AliasKeys)
        {
            if (key == StudioBrushes.CloseHoverBackgroundKey)
            {
                continue;
            }

            Assert.That(StudioPalette.Chroma(ColorOf(target, key)), Is.LessThanOrEqualTo(12),
                $"алиас {key} должен быть нейтральным");
        }
    }

    [Test]
    public void Apply_SystemHighlight_IsNeutral()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));

        Color highlight = ColorOf(target, SystemColors.HighlightBrushKey);

        Assert.That(StudioPalette.Chroma(highlight), Is.LessThanOrEqualTo(6), "выделение нативных контролов должно быть серым");
        // Холодный сдвиг допустим, но цвет обязан остаться нейтральным (см. токены палитры).
        Assert.That(highlight, Is.EqualTo(StudioPalette.Dark.Selected));
        Assert.That(ColorOf(target, SystemColors.HighlightTextBrushKey), Is.EqualTo(StudioPalette.Dark.Foreground));
        Assert.That(ColorOf(target, SystemColors.InactiveSelectionHighlightBrushKey),
            Is.EqualTo(StudioPalette.Dark.SurfaceAlt));
    }

    [Test]
    public void Apply_LightPalette_IsUsedForLightTheme()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Light));

        Assert.That(ColorOf(target, StudioBrushes.SurfaceKey), Is.EqualTo(StudioPalette.Light.Surface));
        Assert.That(ColorOf(target, StudioBrushes.ForegroundKey), Is.EqualTo(StudioPalette.Light.Foreground));
        Assert.That(ColorOf(target, StudioBrushes.SeparatorKey), Is.EqualTo(StudioPalette.Light.Separator));
    }

    [Test]
    public void Apply_OverlayAliases_ComeFromPalette()
    {
        var target = new ResourceDictionary();

        StudioBrushes.ApplyPalette(target, StudioPalette.For(StudioTheme.Dark));

        Color fill = ColorOf(target, StudioBrushes.OverlayFillKey);
        Assert.That(fill.A, Is.EqualTo(StudioPalette.OverlayFillAlpha));
        Assert.That(fill.R, Is.EqualTo(StudioPalette.Dark.Surface.R));
        Assert.That(ColorOf(target, StudioBrushes.OverlayStrokeKey), Is.EqualTo(StudioPalette.Dark.SeparatorStrong));
    }

    [Test]
    public void Apply_MenuSeparatorAlias_ComesFromPalette()
    {
        var dark = new ResourceDictionary();

        StudioBrushes.ApplyPalette(dark, StudioPalette.For(StudioTheme.Dark));

        // Алиас нужен XAML-шаблонам меню: линия разделителя меню светлее обычного hairline зон.
        Assert.That(ColorOf(dark, StudioBrushes.MenuSeparatorKey), Is.EqualTo(Color.FromRgb(0x75, 0x75, 0x75)));
        Assert.That(ColorOf(dark, StudioBrushes.MenuSeparatorKey), Is.Not.EqualTo(ColorOf(dark, StudioBrushes.SeparatorKey)),
            "Studio.MenuSeparator — отдельный алиас, а не Studio.Separator");

        var light = new ResourceDictionary();

        StudioBrushes.ApplyPalette(light, StudioPalette.For(StudioTheme.Light));

        Assert.That(ColorOf(light, StudioBrushes.MenuSeparatorKey), Is.EqualTo(StudioPalette.Light.MenuSeparator),
            "алиас следует за палитрой при смене темы");
        Assert.That(ColorOf(light, StudioBrushes.MenuSeparatorKey), Is.Not.EqualTo(ColorOf(light, StudioBrushes.SeparatorKey)));
    }


    private static Color ColorOf(ResourceDictionary target, object key)
    {
        Assert.That(target.Contains(key), Is.True, $"не заполнена кисть {key}");
        Assert.That(target[key], Is.InstanceOf<SolidColorBrush>(), $"{key} должен быть SolidColorBrush");

        var brush = (SolidColorBrush)target[key];
        Assert.That(brush.IsFrozen, Is.True, $"{key} должен быть заморожен");
        return brush.Color;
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
