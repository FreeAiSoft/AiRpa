using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

using NUnit.Framework;

using RPA.Controls;
using RPA.CSharpExpressionEditor;
using RPA.Entities;
using RPA.Enums;
using RPA.Helpers;
using RPA.Shared.Models;

namespace AiRpaStudio.Tests;

/// <summary>
/// Оформление контекстных меню дизайнера: собственные шаблоны на палитре (<c>StudioMenuTheme</c>),
/// а не только локальные <c>Background</c>/<c>Foreground</c> поверх чужого шаблона.
/// <para>
/// Дефект, который держат эти тесты: меню в таблицах «Переменные»/«Аргументы» выглядело белым с белыми
/// буквами. Причина двухслойная: (1) меню живёт в popup и в проходы темы по дереву дизайнера не попадает;
/// (2) рисовали его чужие шаблоны (<c>MaterialDesignContextMenu</c>/<c>MaterialDesignMenuItem</c> из
/// <c>App.xaml</c>, в тестовом процессе — системный Aero2) — локальные кисти до отрисовки доходили
/// не полностью, а подсветка пункта строится от <c>Foreground</c> (светлая накладка на тёмной теме).
/// Поэтому проверки не верят кистям меню «на слово», а открывают настоящее меню в окне и смотрят на
/// материализованные части шаблона.
/// </para>
/// </summary>
[Apartment(ApartmentState.STA)]
public class StudioMenuThemeTests
{
    // --- Фабрика меню: свои шаблон, панель пунктов и стиль контейнера. ---

    [Test]
    public void CreateEditingContextMenu_HasOwnTemplates()
    {
        ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
        List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(menu.Template, Is.Not.Null,
                "меню осталось на чужом шаблоне (MaterialDesign/Aero2): локальные кисти внешний вид не гарантируют");
            Assert.That(menu.ItemContainerStyleSelector, Is.Not.Null,
                "у пунктов нет своего стиля: рисует чужой шаблон пункта, а его подсветка строится от Foreground");
            Assert.That(menu.ItemContainerStyle, Is.Null,
                "ItemContainerStyle нельзя ставить на меню: он применяется и к Separator, и падает на TargetType");
            Assert.That(items, Has.Count.EqualTo(3));
            Assert.That(
                items.All(item => item.Style != null
                    && item.Style.Setters.OfType<Setter>().Any(setter => setter.Property == Control.TemplateProperty)),
                Is.True,
                "пункт обязан получить стиль с собственным шаблоном: иначе тень/подсветка/углы приходят из чужого словаря");
            Assert.That(menu.ItemsPanel, Is.Not.Null, "ItemsPresenter без ItemsPanel не рисует пункты вовсе");
            Assert.That(items.All(item => WfThemeStyles.IsThemed(item.Style)), Is.True,
                "стиль пункта обязан быть помечен как стиль темизатора");
            Assert.That(WfThemeStyles.PaletteOf(items[0].Style), Is.SameAs(StudioPalette.Dark),
                "стиль пункта обязан помнить палитру: иначе смена темы не пересоберёт шаблон");
        });
    }

    [Test]
    public void CreateEditingContextMenu_RendersPaletteWithoutApplicationResources()
    {
        // В тестовом процессе нет словарей MaterialDesign — это ровно тот случай, когда меню рисует чужой
        // (системный) шаблон: так и появлялась светлая плашка с белыми буквами.
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        Window window = ShowWindow(designer);

        try
        {
            ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
            Open(menu, designer, window);

            Assert.Multiple(() =>
            {
                Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(StudioPalette.Dark.Surface),
                    "поверхность меню осталась светлой: шаблон чужой");
                Assert.That(TextBackdrops(menu), Is.All.EqualTo(StudioPalette.Dark.Surface),
                    "за буквами пунктов светлая плашка чужого шаблона");
                Assert.That(TextColors(menu), Is.SubsetOf(TextTokens(StudioPalette.Dark)),
                    "буквы пунктов не на палитре: на тёмной поверхности их не видно");
                Assert.That(
                    menu.Items.OfType<MenuItem>().All(item => item.Template != null
                        && item.Template.FindName(StudioMenuTheme.MenuItemBorderPartName, item) is Border),
                    Is.True,
                    "контейнеры пунктов остались на чужом шаблоне: ItemContainerStyle не применился");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void CreateEditingContextMenu_HasNoLightPlates()
    {
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        Window window = ShowWindow(designer);

        try
        {
            ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
            Open(menu, designer, window);

            double surface = StudioPalette.Luminance(StudioPalette.Dark.Surface);
            HashSet<Color> paletteColors = PaletteColors(StudioPalette.Dark);
            var light = new List<string>();

            foreach (Border border in VisualWalk(menu).OfType<Border>())
            {
                if (!(border.Background is SolidColorBrush solid) || solid.Color.A == 0)
                {
                    continue;
                }

                if (!paletteColors.Contains(solid.Color)
                    && StudioPalette.Luminance(solid.Color) > surface + WfThemeStyles.LightPlateThreshold)
                {
                    light.Add($"{border.Name}: {solid.Color}");
                }
            }

            Assert.That(light, Is.Empty, "светлые плашки в меню: " + string.Join(", ", light));
            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void CreateEditingContextMenu_TextIsReadableInBothThemes()
    {
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        Window window = ShowWindow(designer);

        try
        {
            foreach (StudioThemeColors palette in new[] { StudioPalette.Dark, StudioPalette.Light })
            {
                ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(palette);

                // Недоступная команда (в таблице пространств имён ячейки только для чтения) обязана
                // читаться приглушённым текстом, а не пропадать.
                MenuItem disabled = menu.Items.OfType<MenuItem>().Last();
                disabled.IsEnabled = false;

                Open(menu, designer, window);

                Color plate = ColorOf(MenuPlate(menu).Background);
                Color disabledText = ColorOf(disabled.Foreground);

                Assert.Multiple(() =>
                {
                    Assert.That(plate, Is.EqualTo(palette.Surface));
                    Assert.That(TextColors(menu), Is.SubsetOf(TextTokens(palette)),
                        "текст меню не на палитре: чужой шаблон оставил свои буквы");
                    Assert.That(Contrast(palette.Foreground, plate), Is.GreaterThanOrEqualTo(4.5),
                        $"текст на поверхности меню не читается ({(palette.IsDark ? "dark" : "light")})");
                    Assert.That(disabledText, Is.EqualTo(palette.ForegroundMuted),
                        "недоступный пункт обязан быть ForegroundMuted, а не белым/системным");
                    Assert.That(Contrast(disabledText, plate), Is.GreaterThanOrEqualTo(3d),
                        "недоступный пункт не читается на поверхности меню");
                });

                Close(menu, window);
            }
        }
        finally
        {
            window.Close();
        }
    }


    [Test]
    public void CreateEditingContextMenu_RendersNestedSubmenuItems()
    {
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        Window window = ShowWindow(designer);

        try
        {
            ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
            MenuItem parent = menu.Items.OfType<MenuItem>().First();
            _ = parent.Items.Add(new MenuItem { Header = "Вставить точку останова" });
            _ = parent.Items.Add(new MenuItem { Header = "Удалить точку останова" });

            Open(menu, designer, window);

            parent.IsSubmenuOpen = true;
            Pump(window);

            Popup popup = parent.Template?.FindName("PART_Popup", parent) as Popup;
            Assert.That(popup, Is.Not.Null, "PART_Popup обязан быть в шаблоне пункта меню");
            Assert.That(popup.IsOpen, Is.True, "подменю не открылось");

            List<string> texts = Walk(popup.Child)
                .OfType<TextBlock>()
                .Where(text => !string.IsNullOrEmpty(text.Text))
                .Select(text => text.Text)
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(texts, Does.Contain("Вставить точку останова"),
                    "вложенные пункты не отрисовываются: в PART_Popup нет ItemsPresenter");
                Assert.That(texts, Does.Contain("Удалить точку останова"),
                    "вложенные пункты не отрисовываются: в PART_Popup нет ItemsPresenter");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void CreateEditingContextMenu_ShowsSubmenuChevron()
    {
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        Window window = ShowWindow(designer);

        try
        {
            ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
            MenuItem parent = menu.Items.OfType<MenuItem>().First();
            _ = parent.Items.Add(new MenuItem { Header = "Вставить точку останова" });
            MenuItem leaf = menu.Items.OfType<MenuItem>().Skip(1).First();

            Open(menu, designer, window);

            var parentArrow = parent.Template?.FindName(StudioMenuTheme.SubmenuArrowPartName, parent) as System.Windows.Shapes.Path;
            var leafArrow = leaf.Template?.FindName(StudioMenuTheme.SubmenuArrowPartName, leaf) as System.Windows.Shapes.Path;

            Assert.Multiple(() =>
            {
                Assert.That(parentArrow, Is.Not.Null, "у шаблона пункта должен быть шеврон подменю");
                Assert.That(parentArrow.Visibility, Is.EqualTo(Visibility.Visible),
                    "пункт-подкатегория обязан показывать шеврон справа");
                Assert.That(parentArrow.Fill, Is.InstanceOf<SolidColorBrush>());
                Assert.That(ColorOf(parentArrow.Fill), Is.EqualTo(StudioPalette.Dark.Foreground),
                    "шеврон обязан быть в цвете текста пункта");

                Assert.That(leafArrow, Is.Not.Null, "у шаблона листового пункта тоже есть шеврон, но свёрнут");
                Assert.That(leafArrow.Visibility, Is.EqualTo(Visibility.Collapsed),
                    "у пункта без подменю шеврона быть не должно");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }


    // --- Перекраска: меню создаётся один раз, тема меняется. ---

    [Test]
    public void RecolorEditingContextMenu_RebuildsTemplatesForNewPalette()
    {
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        Window window = ShowWindow(designer);

        try
        {
            ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
            Open(menu, designer, window);
            Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(StudioPalette.Dark.Surface),
                "предпосылка: меню отрисовано тёмной палитрой");
            Close(menu, window);

            ControlTemplate darkTemplate = menu.Template;
            Style darkStyle = menu.Items.OfType<MenuItem>().First().Style;

            WfDesignerTheme.RecolorEditingContextMenu(menu, StudioPalette.Light);
            Open(menu, designer, window);

            Assert.Multiple(() =>
            {
                Assert.That(menu.Template, Is.Not.SameAs(darkTemplate),
                    "шаблон меню не пересобран: в нём остались кисти прежней темы");
                Assert.That(menu.Items.OfType<MenuItem>().First().Style, Is.Not.SameAs(darkStyle),
                    "стиль пунктов не пересобран: подсветка осталась от прежней палитры");
                Assert.That(WfThemeStyles.PaletteOf(menu.Items.OfType<MenuItem>().First().Style), Is.SameAs(StudioPalette.Light));
                Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(StudioPalette.Light.Surface),
                    "меню, созданное в тёмной теме, обязано перекрашиваться при смене темы");
                Assert.That(TextColors(menu), Is.SubsetOf(TextTokens(StudioPalette.Light)),
                    "текст меню остался от прежней палитры");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    // --- Меню самого WF-дизайнера (не наша фабрика): popup вне дерева, поэтому нужен общий проход. ---

    [Test]
    public void Apply_ThemesForeignDesignerContextMenu()
    {
        StudioThemeColors palette = ExpectedPalette();
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        var field = new TextBox();
        designer.Children.Add(field);
        Window window = ShowWindow(designer);

        try
        {
            Pump(window);
            WfDesignerTheme.ApplyToApplication();

            ContextMenu menu = CreateForeignMenu();
            field.ContextMenu = menu;

            Open(menu, field, window);

            Assert.Multiple(() =>
            {
                Assert.That(StudioMenuTheme.PaletteOf(menu), Is.Not.Null,
                    "общий проход по меню дизайнера не сработал: меню осталось на чужом стиле");
                Assert.That(menu.Template, Is.Not.Null);
                Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(palette.Surface),
                    "белая плашка чужого шаблона осталась: меню в popup не попадает в проход по дереву дизайнера");
                Assert.That(TextColors(menu), Is.SubsetOf(TextTokens(palette)),
                    "белые буквы на белой плашке: текст меню не перекрашен");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_ThemesDesignerMenuWithSeparator()
    {
        // Меню самого WF (например контекстное меню панели «Свойства») содержит разделители. Правый клик
        // поднимает ContextMenuOpening ДО показа меню — на этом проходе стиль уже наш, поэтому генератор
        // контейнеров не падает на Separator, а разделитель получает hairline палитры.
        StudioThemeColors palette = ExpectedPalette();
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        var field = new TextBox();
        designer.Children.Add(field);
        Window window = ShowWindow(designer);

        try
        {
            Pump(window);
            WfDesignerTheme.ApplyToApplication();

            ContextMenu menu = CreateForeignMenu();
            Separator separator = new Separator();
            _ = menu.Items.Add(separator);
            field.ContextMenu = menu;

            // Правый клик в дизайнере: ContextMenuOpening приходит до показа меню (WPF поднимает его на
            // элементе, у которого есть ContextMenu) — этот проход подключает StudioMenuTheme.Hook().
            StudioMenuTheme.PrepareOpen(menu, field);

            Assert.Multiple(() =>
            {
                Assert.That(menu.ItemContainerStyle, Is.Null,
                    "чужой ItemContainerStyle снят до показа меню: иначе Separator роняет открытие");
                Assert.That(WfThemeStyles.IsThemed(separator.Style), Is.True,
                    "разделитель обязан получить стиль палитры");
            });

            Assert.DoesNotThrow(() => Open(menu, field, window));
            Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(palette.Surface),
                "меню с разделителем обязано темизироваться так же, как меню без него");
            Assert.That(WfThemeStyles.PaletteOf(separator.Style), Is.SameAs(palette),
                "стиль разделителя обязан помнить палитру: иначе смена темы не пересоберёт линию");
            Assert.That(ColorOf(SeparatorLine(separator).Background), Is.EqualTo(palette.MenuSeparator),
                "линия разделителя обязана быть токеном MenuSeparator, а не Separator/чужим делителем");

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }



    [Test]
    public void Apply_StylesSeparatorAddedAfterPrepareOpen()
    {
        // WF наполняет своё меню в ответ на Opened — то есть после того, как меню уже темизировано
        // PrepareOpen. Разделитель, добавленный в этот момент, WPF отдаёт чужому стилю (в приложении —
        // делитель MaterialDesign), поэтому его обязан добрать последний проход по дереву меню.
        StudioThemeColors palette = ExpectedPalette();
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        var field = new TextBox();
        designer.Children.Add(field);
        Window window = ShowWindow(designer);

        try
        {
            Pump(window);
            WfDesignerTheme.ApplyToApplication();

            ContextMenu menu = CreateForeignMenu();
            var late = new Separator();
            field.ContextMenu = menu;

            StudioMenuTheme.PrepareOpen(menu, field);

            // WF наполняет меню на Opened: обработчик класса (наш) уже отработал, разделителя в меню нет.
            menu.Opened += (sender, args) => _ = menu.Items.Add(late);

            Assert.DoesNotThrow(() => Open(menu, field, window));

            Assert.Multiple(() =>
            {
                Assert.That(menu.Items.OfType<Separator>().Contains(late), Is.True,
                    "предпосылка: разделитель добавлен уже после Apply");
                Assert.That(WfThemeStyles.IsThemed(late.Style), Is.True,
                    "разделитель, добавленный на Opened, остался на чужом стиле");
                Assert.That(WfThemeStyles.PaletteOf(late.Style), Is.SameAs(palette),
                    "стиль разделителя обязан помнить палитру");
                Assert.That(ColorOf(SeparatorLine(late).Background), Is.EqualTo(palette.MenuSeparator),
                    "линия разделителя, добавленного на Opened, не на палитре");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Apply_StylesSeparatorInNestedSubmenu()
    {
        // Разделитель вложенного подменю: Separator — свой контейнер, селектор стиля для него не
        // спрашивают, а обход пунктов был только по верхнему уровню. Стиль не ставился вовсе, и линию
        // рисовал чужой шаблон.
        StudioThemeColors palette = ExpectedPalette();
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        var field = new TextBox();
        designer.Children.Add(field);
        Window window = ShowWindow(designer);

        try
        {
            Pump(window);
            WfDesignerTheme.ApplyToApplication();

            ContextMenu menu = CreateForeignMenu();
            MenuItem parent = menu.Items.OfType<MenuItem>().First();
            var nested = new Separator();
            _ = parent.Items.Add(new MenuItem { Header = "Вставить точку останова" });
            _ = parent.Items.Add(nested);
            field.ContextMenu = menu;

            StudioMenuTheme.PrepareOpen(menu, field);

            Assert.That(WfThemeStyles.IsThemed(nested.Style), Is.True,
                "разделитель вложенного подменю остался на чужом стиле");

            Assert.DoesNotThrow(() => Open(menu, field, window));
            parent.IsSubmenuOpen = true;
            Pump(window);

            Assert.Multiple(() =>
            {
                Assert.That(WfThemeStyles.PaletteOf(nested.Style), Is.SameAs(palette),
                    "стиль разделителя подменю обязан помнить палитру");
                Assert.That(ColorOf(SeparatorLine(nested).Background), Is.EqualTo(palette.MenuSeparator),
                    "линия разделителя вложенного подменю не на палитре");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Hook_LeavesMenusOutsideDesignerAlone()
    {
        // Общий проход ставится на класс ContextMenu, поэтому обязан ограничиваться поверхностью
        // дизайнера: меню AvalonDock, дерева проекта и чата живут на своих стилях.
        var host = new Grid { Background = Brushes.White };
        var field = new TextBox();
        host.Children.Add(field);
        Window window = ShowWindow(host);

        try
        {
            Pump(window);
            WfDesignerTheme.ApplyToApplication();

            ContextMenu menu = CreateForeignMenu();
            field.ContextMenu = menu;

            Open(menu, field, window);

            Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(Colors.White),
                "меню вне поверхности дизайнера не должно перекрашиваться");

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    // --- Барный слой: верхняя полоса на эталонном стиле (этап 3 плана). ---
    // Шапки полосы (Файл / Настройки / Инструменты) остаются на своих XAML-шаблонах, а выпадающие
    // пункты, вложенные подменю и разделители получают эталонный вид. Поэтому
    // ItemContainerStyleSelector ставится не на Menu, а на каждый пункт первого уровня.

    [Test]
    public void ApplyBar_KeepsBarHeaderTemplates()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = ShowWindow(new Grid());
        Menu menu = CreateBar(out MenuItem file, out MenuItem settings);

        try
        {
            ((Grid)window.Content).Children.Add(menu);
            Pump(window);

            ControlTemplate barHeader = file.Template;
            StudioMenuTheme.ApplyBar(menu, palette);

            Assert.Multiple(() =>
            {
                Assert.That(menu.ItemContainerStyleSelector, Is.Null,
                    "селектор на само меню раздал бы эталонный стиль шапкам полосы: их вид задан XAML");
                Assert.That(file.Style, Is.Null,
                    "шапка полосы осталась без своего XAML-стиля: эталонный стиль шапкам не ставится");
                Assert.That(WfThemeStyles.IsThemed(file.Style), Is.False, "шапка полосы не перестилизуется");
                Assert.That(file.Template, Is.SameAs(barHeader), "шаблон шапки полосы не менялся");
                Assert.That(settings.Style, Is.Null, "вторая шапка полосы тоже не перестилизуется");
                Assert.That(
                    menu.Items.OfType<MenuItem>().All(item => item.ItemContainerStyleSelector != null),
                    Is.True,
                    "селектор ставится на каждый пункт первого уровня: тогда его дети получают эталон");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ApplyBar_StylesDropdownItemsAndSeparators()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = ShowWindow(new Grid());
        Menu menu = CreateBar(out MenuItem file, out _);
        MenuItem save = file.Items.OfType<MenuItem>().First();
        var separator = file.Items.OfType<Separator>().First();

        try
        {
            ((Grid)window.Content).Children.Add(menu);
            Pump(window);

            StudioMenuTheme.ApplyBar(menu, palette);
            file.IsSubmenuOpen = true;
            Pump(window);

            Assert.Multiple(() =>
            {
                Assert.That(save.Style, Is.SameAs(StudioMenuTheme.MenuItemStyle(palette)),
                    "пункт выпадающего списка обязан получить эталонный стиль пункта");
                Assert.That(WfThemeStyles.PaletteOf(save.Style), Is.SameAs(palette),
                    "стиль пункта обязан помнить палитру: иначе смена темы не пересоберёт вид полосы");
                Assert.That(save.ItemContainerStyleSelector, Is.Not.Null,
                    "подменю пункта обязано получить селектор: его дети тоже эталонные");
                Assert.That(separator.Style, Is.SameAs(StudioMenuTheme.MenuSeparatorStyle(palette)),
                    "разделитель полосы обязан получить эталонный стиль разделителя");
                Assert.That(ColorOf(SeparatorLine(separator).Background), Is.EqualTo(palette.MenuSeparator),
                    "линия разделителя полосы обязана быть токеном MenuSeparator");
            });

            file.IsSubmenuOpen = false;
            Pump(window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ApplyBar_StylesNestedSubmenu()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = ShowWindow(new Grid());
        Menu menu = CreateBar(out MenuItem file, out _);
        MenuItem open = file.Items.OfType<MenuItem>().First();
        var nested = new MenuItem { Header = "Открыть XAML" };
        var nestedSeparator = new Separator();
        _ = open.Items.Add(nested);
        _ = open.Items.Add(nestedSeparator);

        try
        {
            ((Grid)window.Content).Children.Add(menu);
            Pump(window);

            StudioMenuTheme.ApplyBar(menu, palette);
            file.IsSubmenuOpen = true;
            Pump(window);
            open.IsSubmenuOpen = true;
            Pump(window);

            Assert.Multiple(() =>
            {
                Assert.That(nested.Style, Is.SameAs(StudioMenuTheme.MenuItemStyle(palette)),
                    "пункт вложенного подменю полосы обязан быть эталонным");
                Assert.That(nestedSeparator.Style, Is.SameAs(StudioMenuTheme.MenuSeparatorStyle(palette)),
                    "разделитель вложенного подменю полосы остался на чужом стиле");
                Assert.That(ColorOf(SeparatorLine(nestedSeparator).Background), Is.EqualTo(palette.MenuSeparator),
                    "линия разделителя вложенного подменю не на палитре");
            });

            file.IsSubmenuOpen = false;
            Pump(window);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ApplyBar_StylesItemsAddedAfterApply()
    {
        // Полоса наполняется и после применения темы (WF-меню, привязки): поздний пункт обязан
        // получить эталонный стиль, а не чужой неявный.
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = ShowWindow(new Grid());
        Menu menu = CreateBar(out MenuItem file, out _);

        try
        {
            ((Grid)window.Content).Children.Add(menu);
            Pump(window);

            StudioMenuTheme.ApplyBar(menu, palette);

            var late = new MenuItem { Header = "Поздний пункт" };
            var lateSeparator = new Separator();
            // Подменю уже открыто (панель пунктов работает) — так наполняются меню с привязками и меню,
            // которые WF собирает в ответ на Opened: поздние пункты обязаны добрать стиль.
            file.IsSubmenuOpen = true;
            Pump(window);
            _ = file.Items.Add(late);
            _ = file.Items.Add(lateSeparator);
            Pump(window);

            Assert.Multiple(() =>
            {
                Assert.That(late.Style, Is.SameAs(StudioMenuTheme.MenuItemStyle(palette)),
                    "пункт, добавленный после ApplyBar, остался на чужом стиле");
                Assert.That(lateSeparator.Style, Is.SameAs(StudioMenuTheme.MenuSeparatorStyle(palette)),
                    "разделитель, добавленный после ApplyBar, остался на чужом стиле");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ApplyBar_KeepsRecentProjectsInlineStyle()
    {
        // «Недавние проекты» наполняются привязкой: у пункта свой ItemContainerStyle (BasedOn эталона)
        // с обработчиком Click. Барный слой обязан его сохранить — иначе пропадает выбор проекта.
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = ShowWindow(new Grid());
        Menu menu = CreateBar(out MenuItem file, out _);
        MenuItem recent = file.Items.OfType<MenuItem>().Last();

        var inline = new Style(typeof(MenuItem), StudioMenuTheme.MenuItemStyle(palette));
        inline.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding("Name")));
        var clicks = new List<string>();
        inline.Setters.Add(new EventSetter(
            MenuItem.ClickEvent,
            new RoutedEventHandler((sender, args) => clicks.Add(((MenuItem)sender).Header as string))));
        recent.ItemContainerStyle = inline;
        recent.ItemsSource = new[] { new { Name = "Проект 1" }, new { Name = "Проект 2" } };

        try
        {
            ((Grid)window.Content).Children.Add(menu);
            Pump(window);

            StudioMenuTheme.ApplyBar(menu, palette);
            file.IsSubmenuOpen = true;
            Pump(window);
            recent.IsSubmenuOpen = true;
            Pump(window);

            var container = recent.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem;

            Assert.Multiple(() =>
            {
                Assert.That(recent.ItemContainerStyle, Is.SameAs(inline),
                    "чужая, но наша по основе стилю-обёртка снята: «Недавние проекты» потеряли обработчик Click");
                Assert.That(container, Is.Not.Null, "пункты «Недавних проектов» не материализовались");
                Assert.That(container.Style, Is.SameAs(inline),
                    "контейнер «Недавних проектов» обязан рисоваться своим стилем на основе эталона");
                Assert.That(container.Template?.FindName(StudioMenuTheme.MenuItemBorderPartName, container),
                    Is.InstanceOf<Border>(),
                    "пункт «Недавних проектов» обязан получить эталонный шаблон через BasedOn");
                Assert.That(WfThemeStyles.PaletteOf(container.Style), Is.SameAs(palette),
                    "стиль «Недавних проектов» обязан помнить палитру");
            });

            container.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.That(clicks, Does.Contain("Проект 1"),
                "обработчик Click из ItemContainerStyle не сработал: стиль снят барным слоем");

            file.IsSubmenuOpen = false;
            Pump(window);
        }
        finally
        {
            window.Close();
        }
    }

    // --- Переиспользуемые части рецепта: фабрики, ключи ресурсов и одна геометрия. ---

    [Test]
    public void Factories_ShareOneThemePerPalette()
    {
        Assert.Multiple(() =>
        {
            Assert.That(StudioMenuTheme.MenuItemStyle(StudioPalette.Dark),
                Is.SameAs(StudioMenuTheme.MenuItemStyle(StudioPalette.Dark)),
                "стиль пункта обязан быть один на палитру: иначе каждый бар и меню строят свои шаблоны");
            Assert.That(StudioMenuTheme.MenuItemStyle(StudioPalette.Light),
                Is.Not.SameAs(StudioMenuTheme.MenuItemStyle(StudioPalette.Dark)),
                "стили разных палитр не должны совпадать");
            Assert.That(StudioMenuTheme.MenuSeparatorStyle(StudioPalette.Dark),
                Is.SameAs(StudioMenuTheme.MenuSeparatorStyle(StudioPalette.Dark)));
            Assert.That(StudioMenuTheme.MenuItemStyleSelector(StudioPalette.Dark), Is.Not.Null,
                "селектор стиля контейнеров обязан быть доступен как часть рецепта");
            Assert.That(StudioMenuTheme.MenuItemsPanel(StudioPalette.Dark), Is.Not.Null);

            ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
            Assert.That(menu.ItemsPanel, Is.SameAs(StudioMenuTheme.MenuItemsPanel(StudioPalette.Dark)),
                "меню и фабрика панели пунктов обязаны брать одну панель");
            Assert.That(menu.ItemContainerStyleSelector, Is.SameAs(StudioMenuTheme.MenuItemStyleSelector(StudioPalette.Dark)),
                "меню и фабрика селектора обязаны брать один селектор");
        });
    }

    [Test]
    public void PublishResources_PublishesItemAndSeparatorStyles()
    {
        var resources = new ResourceDictionary();
        StudioMenuTheme.PublishResources(resources, StudioPalette.Light);

        Assert.Multiple(() =>
        {
            Assert.That(StudioMenuTheme.MenuItemStyleKey, Is.EqualTo("Studio.MenuItemStyle"),
                "ключ ресурса стиля пункта входит в публичный контракт XAML-панелей");
            Assert.That(StudioMenuTheme.MenuSeparatorStyleKey, Is.EqualTo("Studio.MenuSeparatorStyle"));
            Assert.That(resources[StudioMenuTheme.MenuItemStyleKey],
                Is.SameAs(StudioMenuTheme.MenuItemStyle(StudioPalette.Light)),
                "по ключу лежит тот же стиль, что отдаёт фабрика");
            Assert.That(resources[StudioMenuTheme.MenuSeparatorStyleKey],
                Is.SameAs(StudioMenuTheme.MenuSeparatorStyle(StudioPalette.Light)),
                "по ключу лежит тот же стиль разделителя, что отдаёт фабрика");
            Assert.That(WfThemeStyles.PaletteOf((Style)resources[StudioMenuTheme.MenuItemStyleKey]),
                Is.SameAs(StudioPalette.Light),
                "опубликованный стиль обязан помнить палитру: смена темы переопубликует его");
        });

        Assert.DoesNotThrow(() => StudioMenuTheme.PublishResources(null, StudioPalette.Dark));
    }

    [Test]
    public void MenuPanel_MatchesSharedGeometry()
    {
        Border panel = StudioMenuTheme.MenuPanel(StudioPalette.Dark);

        Assert.Multiple(() =>
        {
            Assert.That(ColorOf(panel.Background), Is.EqualTo(StudioPalette.Dark.Surface), "поверхность панели");
            Assert.That(ColorOf(panel.BorderBrush), Is.EqualTo(StudioPalette.Dark.SeparatorStrong), "рамка панели");
            Assert.That(panel.BorderThickness, Is.EqualTo(new Thickness(1)), "рамка панели — 1 px");
            Assert.That(panel.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.MenuCornerRadius)));
            Assert.That(panel.Padding, Is.EqualTo(new Thickness(StudioMenuTheme.MenuPadding)));
            Assert.That(panel.SnapsToDevicePixels, Is.True, "панель не должна размазываться по пикселям");

            Assert.That(StudioMenuTheme.MenuPadding, Is.EqualTo(4d), "padding панели эталона");
            Assert.That(StudioMenuTheme.MenuCornerRadius, Is.EqualTo(6d), "скругление панели эталона");
            Assert.That(StudioMenuTheme.ItemPaddingHorizontal, Is.EqualTo(12d), "padding пункта эталона");
            Assert.That(StudioMenuTheme.ItemPaddingVertical, Is.EqualTo(6d), "padding пункта эталона");
            Assert.That(StudioMenuTheme.ItemCornerRadius, Is.EqualTo(4d), "скругление подложки пункта эталона");
            Assert.That(StudioMenuTheme.GestureMargin, Is.EqualTo(24d), "отступ жеста клавиатуры эталона");
            Assert.That(StudioMenuTheme.SubmenuArrowWidth, Is.EqualTo(5d), "шеврон подменю эталона");
            Assert.That(StudioMenuTheme.SubmenuArrowHeight, Is.EqualTo(7d), "шеврон подменю эталона");
        });
    }

    [Test]
    public void RenderedMenu_MatchesMenuPanelGeometry()
    {
        // Одна геометрия на фабрику (MenuPanel) и на шаблон: если константы разъедутся, здесь красное.
        var designer = new Grid { Name = WfDesignerTheme.DesignerViewElementName };
        Window window = ShowWindow(designer);

        try
        {
            ContextMenu menu = WfDesignerTheme.CreateEditingContextMenu(StudioPalette.Dark);
            Open(menu, designer, window);

            Border plate = MenuPlate(menu);
            Border panel = StudioMenuTheme.MenuPanel(StudioPalette.Dark);
            MenuItem item = menu.Items.OfType<MenuItem>().First();
            var itemBorder = item.Template?.FindName(StudioMenuTheme.MenuItemBorderPartName, item) as Border;
            var arrow = item.Template?.FindName(StudioMenuTheme.SubmenuArrowPartName, item) as System.Windows.Shapes.Path;

            Assert.Multiple(() =>
            {
                Assert.That(ColorOf(plate.Background), Is.EqualTo(ColorOf(panel.Background)), "поверхность меню");
                Assert.That(ColorOf(plate.BorderBrush), Is.EqualTo(ColorOf(panel.BorderBrush)), "рамка меню");
                Assert.That(plate.BorderThickness, Is.EqualTo(panel.BorderThickness), "толщина рамки меню");
                Assert.That(plate.CornerRadius, Is.EqualTo(panel.CornerRadius), "скругление меню");
                Assert.That(plate.Padding, Is.EqualTo(panel.Padding), "padding меню");
                Assert.That(item.Padding, Is.EqualTo(new Thickness(
                    StudioMenuTheme.ItemPaddingHorizontal,
                    StudioMenuTheme.ItemPaddingVertical,
                    StudioMenuTheme.ItemPaddingHorizontal,
                    StudioMenuTheme.ItemPaddingVertical)), "padding пункта меню");
                Assert.That(itemBorder, Is.Not.Null, "у пункта обязан быть свой шаблон с рамкой");
                Assert.That(itemBorder.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.ItemCornerRadius)),
                    "скругление подложки пункта");
                Assert.That(arrow, Is.Not.Null, "у пункта обязан быть шеврон подменю");
                Assert.That(arrow.Width, Is.EqualTo(StudioMenuTheme.SubmenuArrowWidth), "ширина шеврона");
                Assert.That(arrow.Height, Is.EqualTo(StudioMenuTheme.SubmenuArrowHeight), "высота шеврона");
            });

            Close(menu, window);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// Верхняя полоса, как в MainView: пункты первого уровня со своим XAML-шаблоном по роли, внутри —
    /// выпадающие пункты и разделители.
    /// </summary>
    private static Menu CreateBar(out MenuItem file, out MenuItem settings)
    {
        var menu = new Menu { MinHeight = 26 };

        file = new MenuItem { Header = "Файл", Template = CreateBarHeaderTemplate() };
        _ = file.Items.Add(new MenuItem { Header = "Открыть" });
        _ = file.Items.Add(new Separator());
        _ = file.Items.Add(new MenuItem { Header = "Недавние проекты" });

        settings = new MenuItem { Header = "Настройки", Template = CreateBarHeaderTemplate() };
        _ = settings.Items.Add(new MenuItem { Header = "Сбросить раскладку" });

        _ = menu.Items.Add(file);
        _ = menu.Items.Add(settings);
        return menu;
    }

    /// <summary>Шаблон шапки полосы: аналог <c>MenuItemTopLevelHeaderTemplate</c> из MainView.</summary>
    private static ControlTemplate CreateBarHeaderTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);

        var dock = new FrameworkElementFactory(typeof(DockPanel));
        var header = new FrameworkElementFactory(typeof(ContentPresenter));
        header.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        dock.AppendChild(header);

        var popup = new FrameworkElementFactory(typeof(Popup), "PART_Popup");
        popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
        popup.SetValue(Popup.AllowsTransparencyProperty, true);
        popup.SetValue(Popup.FocusableProperty, false);
        popup.SetValue(
            Popup.IsOpenProperty,
            new TemplateBindingExtension(MenuItem.IsSubmenuOpenProperty));

        var items = new FrameworkElementFactory(typeof(ItemsPresenter));
        popup.AppendChild(items);
        dock.AppendChild(popup);
        border.AppendChild(dock);

        ControlTemplate template = new ControlTemplate(typeof(MenuItem)) { VisualTree = border };
        template.Seal();
        return template;
    }

    // --- Верхнее меню студии (этап 4 плана Menu_Style_Unification_Plan.md). ---
    // Выпадающая панель верхнего меню обязана совпадать с эталоном: поверхность меню, hairline-рамка,
    // радиус 6 и padding 4 — те же константы StudioMenuTheme, что у контекстного меню дизайнера.
    // Пункты выпадающего списка рисует барный слой (StudioMenuTheme.ApplyBar), поэтому XAML-шаблонов
    // пунктов подменю в MainView больше нет: остались только шаблоны шапок полосы (решение 3).

    [Test]
    public void MainMenu_DropdownPanelMatchesSharedGeometry()
    {
        XDocument document = XDocument.Parse(ReadSource(MainViewXaml));
        XElement panel = FindTemplatePart(document, "MenuItemTopLevelHeaderTemplate", "MenuPanel");

        Assert.That(panel, Is.Not.Null, "в шаблоне шапки полосы не найдена панель выпадающего списка MenuPanel");

        Assert.Multiple(() =>
        {
            Assert.That(panel.Name.LocalName, Is.EqualTo("Border"), "панель выпадающего списка — рамка Border");
            Assert.That((string)panel.Attribute("Background"), Is.EqualTo("{DynamicResource Studio.Surface}"),
                "поверхность меню — Studio.Surface (#1B1C21), как у контекстного меню дизайнера");
            Assert.That((string)panel.Attribute("BorderBrush"), Is.EqualTo("{DynamicResource Studio.SeparatorStrong}"),
                "рамка панели — hairline Studio.SeparatorStrong (#48484F)");
            Assert.That((string)panel.Attribute("BorderThickness"), Is.EqualTo("1"), "рамка панели — 1 px");
            Assert.That((string)panel.Attribute("CornerRadius"), Is.EqualTo(Number(StudioMenuTheme.MenuCornerRadius)),
                "скругление панели — как у эталона (StudioMenuTheme.MenuCornerRadius)");
            Assert.That((string)panel.Attribute("Padding"), Is.EqualTo(Number(StudioMenuTheme.MenuPadding)),
                "padding панели — как у эталона (StudioMenuTheme.MenuPadding)");

            XElement presenter = panel.Descendants(Presentation + "ItemsPresenter").FirstOrDefault();
            Assert.That(presenter, Is.Not.Null, "в панели не осталось панели пунктов");
            Assert.That(presenter.Attribute("Margin"), Is.Null,
                "лишний Margin у ItemsPresenter сдвигал пункты: отступ задаёт padding панели");

            XElement scroll = panel.Descendants(Presentation + "ScrollViewer").FirstOrDefault();
            Assert.That(scroll, Is.Not.Null,
                "ScrollViewer оставлен: длинный список «Недавних проектов» иначе не влезает в панель");
            Assert.That((string)scroll.Attribute("CanContentScroll"), Is.EqualTo("True"),
                "построчная прокрутка — как у подменю эталона");
        });
    }

    [Test]
    public void MainMenu_SubmenuItemsUseStudioStyle()
    {
        XDocument document = XDocument.Parse(ReadSource(MainViewXaml));
        string code = ReadSource(MainViewCode);
        XElement menuStyle = FindImplicitStyle(document, "MenuItem");
        XElement menu = document.Descendants(Presentation + "Menu").FirstOrDefault();

        Assert.Multiple(() =>
        {
            Assert.That(FindTemplate(document, "MenuItemSubmenuItemTemplate"), Is.Null,
                "свой шаблон пункта подменю удалён: пункты рисует эталонный стиль StudioMenuTheme");
            Assert.That(FindTemplate(document, "MenuItemSubmenuHeaderTemplate"), Is.Null,
                "свой шаблон пункта с подменю удалён: пункты рисует эталонный стиль StudioMenuTheme");

            Assert.That(menuStyle, Is.Not.Null, "неявный стиль MenuItem обязан остаться: он задаёт вид шапок полосы");
            Assert.That(StyleSetters(menuStyle).Any(setter => (string)setter.Attribute("Property") == "Template"),
                Is.False, "дефолтный шаблон пункта в неявном стиле не нужен: пункты подменю получает барный слой");
            Assert.That(
                StyleTriggerValues(menuStyle, "Role"),
                Is.EquivalentTo(new[] { "TopLevelHeader", "TopLevelItem" }),
                "в неявном стиле остались только роли шапок полосы: SubmenuHeader/SubmenuItem перешли эталону");

            Assert.That(menu, Is.Not.Null, "в MainView не найдено верхнее меню");
            Assert.That((string)menu.Attribute(XamlNamespace + "Name"), Is.EqualTo("MainMenu"),
                "верхнему меню нужно имя: барный слой применяется к нему из кода");

            Assert.That(MethodBody(code, "private void MainView_Loaded(object sender, RoutedEventArgs e)"),
                Does.Contain("ApplyMainMenuTheme()"),
                "на загрузке окна верхнее меню обязано получить эталонный вид");
            Assert.That(MethodBody(code, "private void ReapplyWorkflowControlThemes()"),
                Does.Contain("ApplyMainMenuTheme()"),
                "смена темы обязана пересобирать и верхнее меню: иначе оно останется на кистях прежней палитры");
            Assert.That(MethodBody(code, "private void ApplyMainMenuTheme()"),
                Does.Contain("StudioMenuTheme.ApplyBar("),
                "барный слой — единственная точка оформления верхнего меню");
        });
    }

    [Test]
    public void MainMenu_KeepsBarTemplates()
    {
        XDocument document = XDocument.Parse(ReadSource(MainViewXaml));
        XElement header = FindTemplate(document, "MenuItemTopLevelHeaderTemplate");
        XElement item = FindTemplate(document, "MenuItemTopLevelItemTemplate");
        XElement menuStyle = FindImplicitStyle(document, "MenuItem");

        Assert.Multiple(() =>
        {
            Assert.That(header, Is.Not.Null, "шаблон шапки полосы с подменю обязан остаться");
            Assert.That(item, Is.Not.Null, "шаблон шапки полосы без подменю обязан остаться");

            foreach (XElement template in new[] { header, item })
            {
                XElement presenter = template.Descendants(Presentation + "ContentPresenter").FirstOrDefault();
                Assert.That(presenter, Is.Not.Null, "заголовок шапки полосы рисует ContentPresenter");
                Assert.That((string)presenter.Attribute("Margin"), Is.EqualTo("8,0,8,0"),
                    "вид шапки полосы не меняется (решение 3): отступ заголовка 8,0,8,0");
            }

            Assert.That(
                StyleTriggerSetterValues(menuStyle, "TopLevelHeader", "Template"),
                Is.EqualTo(new[] { "{StaticResource MenuItemTopLevelHeaderTemplate}" }),
                "шапка полосы с подменю рисуется своим XAML-шаблоном");
            Assert.That(
                StyleTriggerSetterValues(menuStyle, "TopLevelItem", "Template"),
                Is.EqualTo(new[] { "{StaticResource MenuItemTopLevelItemTemplate}" }),
                "шапка полосы без подменю рисуется своим XAML-шаблоном");

            XElement popup = header
                .Descendants(Presentation + "Popup")
                .FirstOrDefault();
            Assert.That(popup, Is.Not.Null, "в шаблоне шапки пропал Popup выпадающего списка");
            Assert.That((string)popup.Attribute("Placement"), Is.EqualTo("Bottom"),
                "выпадающий список верхнего меню раскрывается вниз");

            string triggers = header.Element(Presentation + "ControlTemplate.Triggers")?.ToString() ?? string.Empty;
            Assert.That(CountOf(triggers, "{DynamicResource Studio.ToolbarHoverBackground}"), Is.EqualTo(2),
                "подсветка шапки полосы (наведение и открытое подменю) остаётся плоской заливкой полосы");
            Assert.That(triggers, Does.Contain("Property=\"IsEnabled\""),
                "недоступная шапка полосы по-прежнему приглушается");
            Assert.That(triggers, Does.Contain("Value=\"0.5\""), "недоступная шапка полосы — Opacity 0.5");
        });
    }

    [Test]
    public void MainMenu_RecentProjectsStyleBasedOnStudioItemStyle()
    {
        // «Недавние проекты» наполняются привязкой и объявляют свой ItemContainerStyle (заголовок, тултип,
        // обработчик Click). BasedOn="{DynamicResource Studio.MenuItemStyle}" в XAML невозможен: BasedOn —
        // обычное свойство, а DynamicResource работает только для DependencyProperty. Поэтому эталонную
        // базу объявленному стилю подставляет код (StudioMenuTheme.Rebase).
        XDocument document = XDocument.Parse(ReadSource(MainViewXaml));
        string code = ReadSource(MainViewCode);

        XElement recent = document
            .Descendants(Presentation + "MenuItem")
            .FirstOrDefault(item => (string)item.Attribute("ItemsSource") == "{Binding RecentProjects}");

        Assert.That(recent, Is.Not.Null, "подменю «Недавние проекты» не найдено");

        XElement style = recent
            .Elements(Presentation + "MenuItem.ItemContainerStyle")
            .Elements(Presentation + "Style")
            .FirstOrDefault();

        Assert.Multiple(() =>
        {
            Assert.That(style, Is.Not.Null, "у «Недавних проектов» обязан остаться свой контейнерный стиль");
            Assert.That((string)recent.Attribute(XamlNamespace + "Name"), Is.EqualTo("RecentProjectsMenuItem"),
                "пункту нужно имя: его стиль пересобирается кодом");
            Assert.That(style.Attribute("BasedOn"), Is.Null,
                "BasedOn с DynamicResource роняет разбор XAML: базу подставляет код");
            Assert.That(MethodBody(code, "private void ApplyMainMenuTheme()"),
                Does.Contain("StudioMenuTheme.Rebase("),
                "объявленный стиль «Недавних проектов» обязан получить эталонную базу из StudioMenuTheme");
        });
    }

    [Test]
    public void Rebase_WrapsDeclaredStyleOnStudioItemStyle()
    {
        StudioThemeColors palette = StudioPalette.Dark;

        // Объявленный в XAML стиль «Недавних проектов»: привязки и обработчик Click, базы нет.
        var declared = new Style(typeof(MenuItem));
        declared.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding("Name")));
        declared.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding("Path")));
        var clicks = new List<string>();
        declared.Setters.Add(new EventSetter(
            MenuItem.ClickEvent,
            new RoutedEventHandler((sender, args) => clicks.Add(((MenuItem)sender).Header as string))));

        Style rebased = StudioMenuTheme.Rebase(declared, palette);

        var item = new MenuItem { DataContext = new { Name = "Проект 1", Path = @"C:\work\Проект 1" }, Style = rebased };
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        Assert.Multiple(() =>
        {
            Assert.That(rebased, Is.Not.Null, "обёртка обязана собраться");
            Assert.That(rebased, Is.Not.SameAs(declared),
                "объявленный стиль переиспользовать нельзя: BasedOn у запечатанного стиля не меняется");
            Assert.That(rebased.TargetType, Is.EqualTo(typeof(MenuItem)));
            Assert.That(rebased.BasedOn, Is.SameAs(StudioMenuTheme.MenuItemStyle(palette)),
                "база обёртки — эталонный стиль пункта текущей палитры");
            Assert.That(WfThemeStyles.PaletteOf(rebased), Is.SameAs(palette), "обёртка обязана помнить палитру");
            Assert.That(
                rebased.Setters.OfType<Setter>().Any(setter => setter.Property == FrameworkElement.ToolTipProperty),
                Is.True, "сеттеры объявленного стиля обязаны переехать в обёртку");
            Assert.That(clicks, Does.Contain("Проект 1"), "обработчик Click из объявленного стиля потерян");
            Assert.That(StudioMenuTheme.Rebase(null, palette), Is.Null, "пустой стиль не во что оборачивать");
        });
    }

    // --- Инфраструктура разбора XAML MainView и тел методов. ---

    /// <summary>Файл верхнего меню студии и его code-behind.</summary>
    private const string MainViewXaml = @"AiRpaStudio\Views\MainView.xaml";
    private const string MainViewCode = @"AiRpaStudio\Views\MainView.xaml.cs";

    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>Шаблон по ключу ресурса (<c>ControlTemplate x:Key="…"</c>).</summary>
    private static XElement FindTemplate(XDocument document, string key)
    {
        return document
            .Descendants(Presentation + "ControlTemplate")
            .FirstOrDefault(template => (string)template.Attribute(XamlNamespace + "Key") == key);
    }

    /// <summary>Именованная часть шаблона (<c>x:Name</c> внутри <c>ControlTemplate</c>).</summary>
    private static XElement FindTemplatePart(XDocument document, string key, string partName)
    {
        return FindTemplate(document, key)?
            .Descendants()
            .FirstOrDefault(part => (string)part.Attribute(XamlNamespace + "Name") == partName);
    }

    /// <summary>Неявный стиль (<c>Style TargetType="…"</c> без ключа).</summary>
    private static XElement FindImplicitStyle(XDocument document, string targetType)
    {
        return document
            .Descendants(Presentation + "Style")
            .FirstOrDefault(style => style.Attribute(XamlNamespace + "Key") == null
                                     && (string)style.Attribute("TargetType") == targetType);
    }

    private static IEnumerable<XElement> StyleSetters(XElement style)
    {
        return style?.Element(Presentation + "Style.Setters")?.Elements(Presentation + "Setter")
               ?? Enumerable.Empty<XElement>();
    }

    /// <summary>Значения <c>Value</c> триггеров стиля по свойству-условию (например <c>Role</c>).</summary>
    private static string[] StyleTriggerValues(XElement style, string property)
    {
        return style?
            .Element(Presentation + "Style.Triggers")?
            .Elements(Presentation + "Trigger")
            .Where(trigger => (string)trigger.Attribute("Property") == property)
            .Select(trigger => (string)trigger.Attribute("Value"))
            .ToArray() ?? Array.Empty<string>();
    }

    /// <summary>Значения сеттеров внутри триггера с заданным условием (роль пункта → шаблон).</summary>
    private static string[] StyleTriggerSetterValues(XElement style, string triggerValue, string property)
    {
        return style?
            .Element(Presentation + "Style.Triggers")?
            .Elements(Presentation + "Trigger")
            .Where(trigger => (string)trigger.Attribute("Value") == triggerValue)
            .SelectMany(trigger => trigger.Elements(Presentation + "Setter"))
            .Where(setter => (string)setter.Attribute("Property") == property)
            .Select(setter => (string)setter.Attribute("Value"))
            .ToArray() ?? Array.Empty<string>();
    }

    /// <summary>Число так, как его пишет XAML (инвариантная культура, без хвостовых нулей).</summary>
    private static string Number(double value)
    {
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    /// <summary>Тело метода по сигнатуре: от открывающей скобки до парной закрывающей.</summary>
    private static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), "не найден метод " + signature);

        int open = source.IndexOf('{', start);
        Assert.That(open, Is.GreaterThanOrEqualTo(0), "у метода нет тела: " + signature);

        int depth = 0;
        for (int index = open; index < source.Length; index++)
        {
            if (source[index] == '{')
            {
                depth++;
            }
            else if (source[index] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source.Substring(open, index - open + 1);
                }
            }
        }

        Assert.Fail("не закрыта скобка тела метода " + signature);
        return string.Empty;
    }

    // --- Дерево проекта: шесть контекстных меню на эталонном стиле (этап 5 плана). ---
    // Меню дерева объявлены ресурсами ProjectManagerControl и разделяются всеми узлами, поэтому тему
    // ставит сам контрол (ApplyMenuTheme): на загрузке и на каждой смене темы. Общий проход
    // (StudioMenuTheme.Hook) их не трогает — он ограничен поверхностью дизайнера, — а без явного
    // применения они остаются на чужих неявных стилях (MaterialDesign2.Defaults / Aero2): белая панель
    // в тёмной теме и системные разделители.

    private const string ProjectManagerCode = @"AiRpaStudio\Controls\ProjectManagerControl.xaml.cs";

    [Test]
    public void ProjectTreeMenu_AllMenusUseStudioStyle()
    {
        StudioTheme previous = StudioPalette.Current;
        StudioPalette.ApplyCurrent(StudioTheme.Dark);
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = null;

        try
        {
            var control = new ProjectManagerControl();
            window = ShowWindow(control);
            Pump(window);

            Assert.That(ProjectManagerControl.ContextMenuKeys, Has.Length.EqualTo(6),
                "у дерева проекта шесть контекстных меню");

            foreach (string key in ProjectManagerControl.ContextMenuKeys)
            {
                Assert.That(control.TryFindResource(key), Is.InstanceOf<ContextMenu>(),
                    $"в ProjectManagerControl не найдено меню {key}");

                ContextMenu menu = (ContextMenu)control.TryFindResource(key);
                List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();
                List<Separator> separators = menu.Items.OfType<Separator>().ToList();

                Assert.Multiple(() =>
                {
                    Assert.That(menu.Template, Is.Not.Null,
                        $"меню {key} осталось на чужом шаблоне: в тёмной теме оно рисуется белым");
                    Assert.That(menu.ItemContainerStyle, Is.Null,
                        $"меню {key}: ItemContainerStyle ронит открытие на разделителе (свой контейнер)");
                    Assert.That(menu.ItemContainerStyleSelector, Is.SameAs(StudioMenuTheme.MenuItemStyleSelector(palette)),
                        $"меню {key} не получило селектор эталонных стилей контейнеров");
                    Assert.That(menu.HasDropShadow, Is.False,
                        $"меню {key}: тень даёт светлый прямоугольник поверх тёмной темы");
                    Assert.That(ColorOf(menu.Background), Is.EqualTo(palette.Surface),
                        $"поверхность меню {key} не на палитре");
                    Assert.That(ColorOf(menu.Foreground), Is.EqualTo(palette.Foreground),
                        $"текст меню {key} не на палитре");
                    Assert.That(ColorOf(menu.BorderBrush), Is.EqualTo(palette.SeparatorStrong),
                        $"рамка меню {key} не hairline палитры");
                    Assert.That(StudioMenuTheme.PaletteOf(menu), Is.SameAs(palette),
                        $"меню {key} не помечено палитрой: смена темы его не пересоберёт");

                    Assert.That(items, Is.Not.Empty, $"в меню {key} нет пунктов");
                    Assert.That(items.All(item => ReferenceEquals(item.Style, StudioMenuTheme.MenuItemStyle(palette))),
                        Is.True, $"пункты меню {key} остались на чужом стиле пункта");
                    Assert.That(ColorOf(ForegroundOf(StudioMenuTheme.MenuItemStyle(palette))), Is.EqualTo(palette.Foreground),
                        $"текст пункта меню {key} не Foreground палитры");
                    Assert.That(ColorOf(HoverOf(StudioMenuTheme.MenuItemStyle(palette))), Is.EqualTo(palette.Hover),
                        $"подсветка пункта меню {key} не Hover палитры");

                    Assert.That(
                        separators.All(separator => ReferenceEquals(separator.Style, StudioMenuTheme.MenuSeparatorStyle(palette))),
                        Is.True, $"разделители меню {key} остались на чужом стиле");
                });
            }

            // Тему ставит владелец меню: на загрузке контрола и на каждой смене темы. Общий проход по
            // меню дизайнера сюда не доезжает (гейт IsOnDesignerSurface).
            string controlCode = ReadSource(ProjectManagerCode);

            Assert.Multiple(() =>
            {
                Assert.That(MethodBody(controlCode, "internal void ApplyMenuTheme()"),
                    Does.Contain("StudioMenuTheme.Apply("),
                    "меню дерева обязаны идти через единую точку оформления — StudioMenuTheme");
                Assert.That(MethodBody(controlCode, "public ProjectManagerControl()"),
                    Does.Contain("Loaded +="),
                    "меню дерева обязаны получить эталон на загрузке контрола");
                string mainCode = ReadSource(MainViewCode);
                Assert.That(MethodBody(mainCode, "private void ReapplyWorkflowControlThemes()"),
                    Does.Contain("ApplyMenuTheme()"),
                    "смена темы обязана пересобирать и меню дерева проекта");
            });
        }
        finally
        {
            window?.Close();
            StudioPalette.ApplyCurrent(previous);
        }
    }

    [Test]
    public void ProjectTreeMenu_KeepsItemVisibilityRules()
    {
        // Тема ставится на меню-ресурс целиком: шаблон панели, стили пунктов и разделителей. Состав
        // пунктов и их имена она не меняет — видимость по-прежнему решает ProjectTreeMenuRules в
        // ContextMenu_Opened (правило ищет пункт по имени).
        StudioTheme previous = StudioPalette.Current;
        StudioPalette.ApplyCurrent(StudioTheme.Dark);
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = null;

        try
        {
            var control = new ProjectManagerControl();
            var target = new Grid
            {
                Tag = new FSNode(@"C:\work\" + ProjectTreeMenuRules.NativeProjectFileName, FSNodeType.File)
            };
            var root = new Grid();
            root.Children.Add(control);
            root.Children.Add(target);
            window = ShowWindow(root);
            Pump(window);

            ContextMenu menu = (ContextMenu)control.TryFindResource("ProjectFileContext");
            Open(menu, target, window);

            Assert.Multiple(() =>
            {
                Assert.That(ItemByName(menu, ProjectTreeMenuRules.OpenFileMenuItem).Visibility,
                    Is.EqualTo(Visibility.Collapsed), "у project.json «Открыть» скрыто правилом видимости");
                Assert.That(ItemByName(menu, ProjectTreeMenuRules.OpenInCodeEditorMenuItem).Visibility,
                    Is.EqualTo(Visibility.Visible), "«Открыть в редакторе кода» у project.json остаётся видимым");
                Assert.That(ItemByName(menu, ProjectTreeMenuRules.OpenFolderContainingFileMenuItem).Visibility,
                    Is.EqualTo(Visibility.Visible), "«Открыть содержащую папку» у project.json остаётся видимым");
                Assert.That(ItemByName(menu, ProjectTreeMenuRules.OpenInVsMenuItem).Visibility,
                    Is.EqualTo(Visibility.Collapsed), "действия Visual Studio у project.json скрыты");
                Assert.That(ItemByName(menu, ProjectTreeMenuRules.DeleteFileMenuItem).Visibility,
                    Is.EqualTo(Visibility.Collapsed), "у project.json правило оставляет только просмотр и проводник");
                Assert.That(menu.Items.OfType<MenuItem>().All(item => ReferenceEquals(item.Style, StudioMenuTheme.MenuItemStyle(palette))),
                    Is.True, "правило видимости не должно снимать эталонный стиль пунктов");
            });

            Close(menu, window);
        }
        finally
        {
            window?.Close();
            StudioPalette.ApplyCurrent(previous);
        }
    }

    [Test]
    public void ProjectTreeMenu_SwitchesPalette()
    {
        StudioTheme previous = StudioPalette.Current;
        StudioPalette.ApplyCurrent(StudioTheme.Dark);
        Window window = null;

        try
        {
            var control = new ProjectManagerControl();
            window = ShowWindow(control);
            Pump(window);

            ContextMenu menu = (ContextMenu)control.TryFindResource("ProjectContext");
            MenuItem first = menu.Items.OfType<MenuItem>().First();

            Assert.That(first.Style, Is.SameAs(StudioMenuTheme.MenuItemStyle(StudioPalette.Dark)),
                "предпосылка: к загрузке контрола меню уже на тёмной палитре");

            // Смена темы: MainView.ReapplyWorkflowControlThemes вызывает ApplyMenuTheme контрола.
            StudioPalette.ApplyCurrent(StudioTheme.Light);
            control.ApplyMenuTheme();

            Assert.Multiple(() =>
            {
                Assert.That(first.Style, Is.SameAs(StudioMenuTheme.MenuItemStyle(StudioPalette.Light)),
                    "пункт меню дерева остался на шаблоне прежней палитры");
                Assert.That(ColorOf(menu.Background), Is.EqualTo(StudioPalette.Light.Surface),
                    "поверхность меню осталась от прежней темы");
                Assert.That(ColorOf(menu.Foreground), Is.EqualTo(StudioPalette.Light.Foreground),
                    "текст меню остался от прежней темы");
                Assert.That(ColorOf(menu.BorderBrush), Is.EqualTo(StudioPalette.Light.SeparatorStrong),
                    "рамка меню осталась от прежней темы");
                Assert.That(StudioMenuTheme.PaletteOf(menu), Is.SameAs(StudioPalette.Light),
                    "меню не помечено новой палитрой: следующий проход не пересоберёт шаблон");
            });
        }
        finally
        {
            window?.Close();
            StudioPalette.ApplyCurrent(previous);
        }
    }

    /// <summary>Кисть основного текста пункта из сеттера эталонного стиля.</summary>
    private static Brush ForegroundOf(Style style)
    {
        Setter setter = style?.Setters
            .OfType<Setter>()
            .FirstOrDefault(item => item.Property == Control.ForegroundProperty);

        Assert.That(setter, Is.Not.Null, "в эталонном стиле пункта нет сеттера Foreground");
        return setter.Value as Brush;
    }

    /// <summary>Кисть подсветки пункта: значение триггера наведения эталонного стиля.</summary>
    private static Brush HoverOf(Style style)
    {
        Setter setter = style?.Triggers
            .OfType<Trigger>()
            .Where(trigger => trigger.Property == UIElement.IsMouseOverProperty)
            .SelectMany(trigger => trigger.Setters.OfType<Setter>())
            .FirstOrDefault(item => item.Property == Control.BackgroundProperty);

        Assert.That(setter, Is.Not.Null, "в эталонном стиле пункта нет триггера наведения на Hover");
        return setter.Value as Brush;
    }

    /// <summary>Пункт меню по имени из XAML (<c>x:Name</c>): по нему работает правило видимости.</summary>
    private static MenuItem ItemByName(ContextMenu menu, string name)
    {
        MenuItem item = menu?.Items.OfType<MenuItem>().FirstOrDefault(candidate => candidate.Name == name);

        Assert.That(item, Is.Not.Null, $"в меню нет пункта с именем {name}");
        return item;
    }

    // --- Меню редактора C#-выражений: правый клик в поле выражения (этап 6 плана). ---
    // Меню собирается кодом (RoslynExpressionEditorInstance2.CreateEditorContextMenu) и открывается вручную
    // (e.Handled = true, затем IsOpen = true), поэтому общий проход StudioMenuTheme.Hook до него не доезжает —
    // эталон ставит сама фабрика. До этапа 6 здесь стоял локальный сеттер Background белой кистью: в тёмной
    // теме меню было белым (а подсветка пункта в чужих шаблонах строится от Foreground — белое по белому),
    // подписи — английскими.

    private const string ExpressionEditorMenuCode = @"AiRpaStudio\CSharpExpressionEditor\RoslynExpressionEditorInstance2.cs";

    [Test]
    public void ExpressionEditorMenu_UsesStudioStyle()
    {
        StudioTheme previous = StudioPalette.Current;
        StudioPalette.ApplyCurrent(StudioTheme.Dark);
        StudioThemeColors palette = StudioPalette.Dark;
        Window window = null;

        try
        {
            ContextMenu menu = RoslynExpressionEditorInstance2.CreateEditorContextMenu();
            List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();

            var host = new Grid();
            window = ShowWindow(host);
            Open(menu, host, window);

            Border plate = MenuPlate(menu);

            Assert.Multiple(() =>
            {
                Assert.That(menu.Template, Is.Not.Null,
                    "меню редактора осталось на чужом шаблоне: в тёмной теме оно рисуется белым");
                Assert.That(menu.ItemContainerStyle, Is.Null,
                    "ItemContainerStyle на меню роняет открытие на разделителе (свой контейнер)");
                Assert.That(menu.ItemContainerStyleSelector, Is.SameAs(StudioMenuTheme.MenuItemStyleSelector(palette)),
                    "пункты меню редактора не получили селектор эталонных стилей контейнеров");
                Assert.That(menu.HasDropShadow, Is.False,
                    "тень даёт светлый прямоугольник поверх тёмной темы");
                Assert.That(ColorOf(plate.Background), Is.EqualTo(palette.Surface),
                    "поверхность меню редактора не на палитре");
                Assert.That(ColorOf(menu.Foreground), Is.EqualTo(palette.Foreground),
                    "текст меню редактора не на палитре");
                Assert.That(ColorOf(menu.BorderBrush), Is.EqualTo(palette.SeparatorStrong),
                    "рамка меню редактора не hairline палитры");
                Assert.That(plate.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.MenuCornerRadius)),
                    "скругление панели меню редактора не эталонное");
                Assert.That(plate.Padding, Is.EqualTo(new Thickness(StudioMenuTheme.MenuPadding)),
                    "padding панели меню редактора не эталонный");
                Assert.That(StudioMenuTheme.PaletteOf(menu), Is.SameAs(palette),
                    "меню редактора не помечено палитрой: смена темы его не пересоберёт");

                Assert.That(items, Has.Count.EqualTo(6), "в меню редактора шесть команд правки выражения");
                Assert.That(items.All(item => ReferenceEquals(item.Style, StudioMenuTheme.MenuItemStyle(palette))),
                    Is.True, "пункты меню редактора остались на чужом стиле пункта");
                Assert.That(items.All(item => item.Padding == new Thickness(
                        StudioMenuTheme.ItemPaddingHorizontal,
                        StudioMenuTheme.ItemPaddingVertical,
                        StudioMenuTheme.ItemPaddingHorizontal,
                        StudioMenuTheme.ItemPaddingVertical)),
                    Is.True, "padding пункта не эталонный (12/6)");

                // Тема меняет только вид: команды и жесты клавиатуры остаются на месте.
                Assert.That(items.Select(item => item.Header as string),
                    Is.EqualTo(new[] { "Вырезать", "Копировать", "Вставить", "Отменить", "Повторить", "Выделить всё" }),
                    "подписи меню редактора обязаны быть русскими, как в остальных меню студии");
                Assert.That(items.Select(item => item.InputGestureText),
                    Is.EqualTo(new[] { "Ctrl+X", "Ctrl+C", "Ctrl+V", "Ctrl+Z", "Ctrl+Y", "Ctrl+A" }),
                    "жесты клавиатуры обязаны остаться в правой колонке пункта");
                Assert.That(items.All(item => item.Command != null), Is.True,
                    "команды правки обязаны остаться привязанными: тема не меняет поведение меню");

                // Рендер: за буквами поверхность палитры, сами буквы — токены текста палитры (в тёмной теме
                // это светлый текст; без темы здесь была светлая плашка чужого шаблона).
                Assert.That(TextBackdrops(menu), Is.All.EqualTo(palette.Surface),
                    "за буквами пунктов меню редактора светлая плашка чужого шаблона");
                Assert.That(TextColors(menu), Is.SubsetOf(TextTokens(palette)),
                    "буквы пунктов меню редактора не на палитре");
            });

            Close(menu, window);
        }
        finally
        {
            window?.Close();
            StudioPalette.ApplyCurrent(previous);
        }
    }

    [Test]
    public void ExpressionEditorMenu_SwitchesPalette()
    {
        StudioTheme previous = StudioPalette.Current;
        StudioPalette.ApplyCurrent(StudioTheme.Dark);

        try
        {
            ContextMenu menu = RoslynExpressionEditorInstance2.CreateEditorContextMenu();

            Assert.That(menu.Items.OfType<MenuItem>().First().Style,
                Is.SameAs(StudioMenuTheme.MenuItemStyle(StudioPalette.Dark)),
                "предпосылка: фабрика ставит эталон текущей палитры");

            // Меню создаётся один раз на инстанс редактора, поэтому эталон переставляется перед каждым
            // показом (OnTextAreaContextMenuOpening): здесь это делает тот же StudioMenuTheme.Apply.
            StudioPalette.ApplyCurrent(StudioTheme.Light);
            StudioMenuTheme.Apply(menu, StudioPalette.Active);

            Assert.Multiple(() =>
            {
                Assert.That(menu.Items.OfType<MenuItem>().First().Style,
                    Is.SameAs(StudioMenuTheme.MenuItemStyle(StudioPalette.Light)),
                    "пункт меню редактора остался на шаблоне прежней палитры");
                Assert.That(ColorOf(menu.Background), Is.EqualTo(StudioPalette.Light.Surface),
                    "поверхность меню редактора осталась от прежней темы");
                Assert.That(ColorOf(menu.Foreground), Is.EqualTo(StudioPalette.Light.Foreground),
                    "текст меню редактора остался от прежней темы");
                Assert.That(StudioMenuTheme.PaletteOf(menu), Is.SameAs(StudioPalette.Light),
                    "меню редактора не помечено новой палитрой");
            });
        }
        finally
        {
            StudioPalette.ApplyCurrent(previous);
        }
    }

    [Test]
    public void ExpressionEditorMenu_SourcesGoThroughMenuTheme()
    {
        string source = ReadSource(ExpressionEditorMenuCode);

        string factory = MethodBody(source, "internal static ContextMenu CreateEditorContextMenu()");
        string theme = MethodBody(source, "private static void ApplyStudioMenuTheme(ContextMenu contextMenu)");
        string opening = MethodBody(source, "private void OnTextAreaContextMenuOpening(object sender, ContextMenuEventArgs e)");

        Assert.Multiple(() =>
        {
            Assert.That(source, Does.Not.Contain("Brushes.White"),
                "белая кисть в меню редактора — это дефект «белое меню с белыми буквами» в тёмной теме");
            Assert.That(Regex.Matches(source, @"new ContextMenu").Count, Is.EqualTo(1),
                "меню редактора собирается в одной фабрике: второе new ContextMenu останется без темы");
            Assert.That(factory, Does.Contain("ApplyStudioMenuTheme(contextMenu)"),
                "фабрика обязана ставить эталон студии: меню в popup и в общий проход не попадает");
            Assert.That(theme, Does.Contain("StudioMenuTheme.Apply("),
                "единственная точка оформления меню — StudioMenuTheme");
            Assert.That(opening, Does.Contain("ApplyStudioMenuTheme(TextArea.ContextMenu)"),
                "перед показом эталон переставляется: тема могла смениться при открытом документе");
            Assert.That(factory, Does.Not.Contain("\"Cut\""),
                "подписи меню — русские, как в остальных меню студии");
            Assert.That(factory, Does.Contain("\"Вырезать\""),
                "подпись первого пункта — «Вырезать»");
        });
    }


    // --- Стражи по исходникам. ---

    // --- Стражи по исходникам. ---

    [Test]
    public void Sources_ContextMenuThemeUsesPaletteOnly()
    {
        string source = ReadSource(Path.Combine("AiRpaStudio", "Helpers", "StudioMenuTheme.cs"));

        Assert.Multiple(() =>
        {
            Assert.That(source, Does.Contain("new ControlTemplate(typeof(ContextMenu))"),
                "меню обязано получать собственный шаблон");
            Assert.That(source, Does.Contain("ItemContainerStyle"), "пункты обязаны получать собственный стиль");
            Assert.That(source, Does.Contain("Hook("), "общий проход по меню дизайнера обязан быть");
            Assert.That(source, Does.Contain("ContextMenu.OpenedEvent"),
                "проход по меню подписан на Opened: у popup-ребёнка Loaded обработчикам класса не доставляется");
            Assert.That(source, Does.Contain("ContextMenuService.ContextMenuOpeningEvent"),
                "меню правого клика темизируется до показа: иначе Separator с чужим стилем роняет открытие");
            Assert.That(Regex.IsMatch(source, @"#[0-9A-Fa-f]{6}", RegexOptions.None, TimeSpan.FromSeconds(2)), Is.False,
                "цвета берутся только из StudioPalette");
            Assert.That(Regex.IsMatch(source, @"\bColors\.", RegexOptions.None, TimeSpan.FromSeconds(2)), Is.False,
                "зашитые системные цвета запрещены");
            Assert.That(source, Does.Not.Contain("SystemColors"));
            Assert.That(source, Does.Not.Contain("MaterialDesign.Brush"),
                "кисти MaterialDesign в меню дизайнера запрещены: палитра одна");
            Assert.That(source, Does.Not.Contain("DropShadowEffect"),
                "тень меню даёт светлый прямоугольник поверх тёмной темы");
        });
    }

    [Test]
    public void Sources_FactoryAndRecolorGoThroughMenuTheme()
    {
        string theme = ReadSource(Path.Combine("AiRpaStudio", "Helpers", "WfDesignerTheme.cs"));

        Assert.Multiple(() =>
        {
            Assert.That(theme, Does.Contain("StudioMenuTheme.Apply("),
                "фабрика и перекраска меню обязаны идти через одну точку — StudioMenuTheme");
            Assert.That(CountOf(theme, "StudioMenuTheme.Apply("), Is.EqualTo(1),
                "шаблоны ставятся в одной точке — в перекраске, через которую идёт и фабрика");
            Assert.That(theme, Does.Contain("StudioMenuTheme.Hook()"),
                "общий проход подключается там же, где объявляются ключи дизайнера (старт и смена темы)");
        });
    }

    [Test]
    public void ProjectFile_CompilesContextMenuTheme()
    {
        // SDK-style проект включает файл по маске: стража держит и путь, и имя класса.
        ReadSource(@"AiRpaStudio\Helpers\StudioMenuTheme.cs");
    }

    [Test]
    public void Document_RecordsMenuTemplateInvariant()
    {
        string document = ReadSource(Path.Combine("AiRpaStudio", "docs", "Designer_Variable_ContextMenu_Principles.md"));

        Assert.Multiple(() =>
        {
            Assert.That(document, Does.Contain("StudioMenuTheme"),
                "документ обязан называть единую точку оформления меню");
            Assert.That(document, Does.Contain("popup"), "причина (popup вне проходов темы) должна быть зафиксирована");
            Assert.That(document, Does.Contain("белые буквы"),
                "симптом дефекта должен быть в документе: иначе его снова будут «лечить» локальными кистями");
        });
    }

    // --- Инфраструктура: живое окно, открытие меню, части шаблона. ---

    private static Window ShowWindow(FrameworkElement content)
    {
        var window = new Window { Width = 360, Height = 240, ShowInTaskbar = false, Content = content };
        window.Show();
        return window;
    }

    private static void Open(ContextMenu menu, UIElement target, Window window)
    {
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Center;
        menu.IsOpen = true;
        Pump(window);
        Pump(window);
    }

    private static void Close(ContextMenu menu, Window window)
    {
        menu.IsOpen = false;
        Pump(window);
    }

    /// <summary>Светлое «чужое» меню: так выглядит меню на шаблоне MaterialDesign/Aero2.</summary>
    private static ContextMenu CreateForeignMenu()
    {
        var chrome = new FrameworkElementFactory(typeof(Border));
        chrome.SetValue(Border.BackgroundProperty, Brushes.White);
        chrome.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));

        var itemsPanel = new FrameworkElementFactory(typeof(StackPanel));
        itemsPanel.SetValue(StackPanel.IsItemsHostProperty, true);

        var itemChrome = new FrameworkElementFactory(typeof(Border));
        itemChrome.SetValue(Border.BackgroundProperty, Brushes.White);
        itemChrome.SetValue(Border.PaddingProperty, new Thickness(12, 4, 12, 4));
        itemChrome.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        var itemStyle = new Style(typeof(MenuItem));
        itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
        itemStyle.Setters.Add(new Setter(
            Control.TemplateProperty,
            new ControlTemplate(typeof(MenuItem)) { VisualTree = itemChrome }));

        var menu = new ContextMenu
        {
            Template = new ControlTemplate(typeof(ContextMenu)) { VisualTree = chrome },
            ItemsPanel = new ItemsPanelTemplate(itemsPanel),
            ItemContainerStyle = itemStyle,
            Background = Brushes.White,
            Foreground = Brushes.White
        };

        _ = menu.Items.Add(new MenuItem { Header = "Вырезать" });
        _ = menu.Items.Add(new MenuItem { Header = "Копировать" });
        return menu;
    }

    /// <summary>Фон поверхности меню: часть шаблона по имени, иначе — корневой Border шаблона.</summary>
    /// <summary>
    /// Линия разделителя: корневая рамка применённого шаблона <see cref="Separator"/>. Именно её кисть
    /// видна в меню, поэтому цвет проверяется по ней, а не по <c>Separator.Background</c>.
    /// </summary>
    private static Border SeparatorLine(Separator separator)
    {
        Assert.That(separator, Is.Not.Null);

        Border line = VisualChildren(separator).OfType<Border>().FirstOrDefault();
        Assert.That(line, Is.Not.Null, "у разделителя нет линии: шаблон чужой или ещё не применён");
        return line;
    }

    private static Border MenuPlate(ContextMenu menu)
    {
        Assert.That(menu, Is.Not.Null);

        if (menu.Template?.FindName(StudioMenuTheme.MenuBorderPartName, menu) is Border named)
        {
            return named;
        }

        Border root = VisualChildren(menu).OfType<Border>().FirstOrDefault();
        Assert.That(root, Is.Not.Null, "шаблон меню не отрисован: у меню нет ни фона, ни рамки");
        return root;
    }

    private static List<Color> TextColors(DependencyObject root)
    {
        List<TextBlock> texts = Walk(root).OfType<TextBlock>().Where(text => !string.IsNullOrEmpty(text.Text)).ToList();
        Assert.That(texts, Is.Not.Empty, "текст пунктов меню не отрисован");
        return texts.Select(text => ColorOf(text.Foreground)).Distinct().ToList();
    }

    /// <summary>
    /// Первая непрозрачная кисть фона под каждым текстом меню — то, что реально видно за буквами.
    /// Так ловится светлая плашка чужого шаблона, даже если сам пункт объявил прозрачный фон.
    /// </summary>
    private static List<Color> TextBackdrops(DependencyObject root)
    {
        List<TextBlock> texts = Walk(root).OfType<TextBlock>().Where(text => !string.IsNullOrEmpty(text.Text)).ToList();
        Assert.That(texts, Is.Not.Empty, "текст пунктов меню не отрисован");

        return texts.Select(text => ColorOf(OpaqueBackdropOf(text))).ToList();
    }

    private static Brush OpaqueBackdropOf(DependencyObject element)
    {
        for (DependencyObject current = element; current != null; current = ParentOf(current))
        {
            Brush background = BackgroundOf(current);
            if (background is SolidColorBrush solid && solid.Color.A != 0)
            {
                return background;
            }
        }

        return Brushes.Transparent;
    }

    private static Brush BackgroundOf(DependencyObject element)
    {
        if (element is Control control)
        {
            return control.Background;
        }

        if (element is Panel panel)
        {
            return panel.Background;
        }

        return element is Border border ? border.Background : null;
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


    private static HashSet<Color> PaletteColors(StudioThemeColors palette)
    {
        return new HashSet<Color>(palette.Tokens.Values);
    }

    /// <summary>
    /// Токены текста меню: основной и приглушённый. Приглушённый — это норма: пункт с командой,
    /// которая сейчас недоступна (нет выделения/фокуса), WPF сам делает <c>IsEnabled = false</c>.
    /// </summary>
    private static HashSet<Color> TextTokens(StudioThemeColors palette)
    {
        return new HashSet<Color> { palette.Foreground, palette.ForegroundMuted };
    }

    /// <summary>Отношение контраста WCAG: 1 — неразличимо, 21 — чёрное на белом.</summary>
    private static double Contrast(Color first, Color second)
    {
        double a = RelativeLuminance(first);
        double b = RelativeLuminance(second);

        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double RelativeLuminance(Color color)
    {
        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    private static double Channel(byte value)
    {
        double channel = value / 255d;
        return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    private static StudioThemeColors ExpectedPalette()
    {
        return StudioPalette.Active;
    }

    private static Color ColorOf(Brush brush)
    {
        Assert.That(brush, Is.InstanceOf<SolidColorBrush>(), "ожидалась однотонная кисть");
        return ((SolidColorBrush)brush).Color;
    }

    /// <summary>Протягивает очередь диспетчера до отложенных проходов темизации.</summary>
    private static void Pump(Window window)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }

    private static IEnumerable<DependencyObject> VisualChildren(DependencyObject root)
    {
        int count = root is Visual ? VisualTreeHelper.GetChildrenCount(root) : 0;
        for (int index = 0; index < count; index++)
        {
            yield return VisualTreeHelper.GetChild(root, index);
        }
    }

    /// <summary>Только визуальное поддерево: у меню логические дети и шаблон пересекаются.</summary>
    private static IEnumerable<DependencyObject> VisualWalk(DependencyObject root)
    {
        foreach (DependencyObject child in VisualChildren(root))
        {
            yield return child;

            foreach (DependencyObject descendant in VisualWalk(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>Логические дети (до применения шаблона) плюс визуальные (после).</summary>
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        HashSet<DependencyObject> seen = new HashSet<DependencyObject>();

        if (root != null)
        {
            seen.Add(root);
        }

        foreach (DependencyObject element in WalkCore(root, seen))
        {
            yield return element;
        }
    }

    private static IEnumerable<DependencyObject> WalkCore(DependencyObject root, HashSet<DependencyObject> seen)
    {
        if (root == null)
        {
            yield break;
        }

        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject logical && seen.Add(logical))
            {
                yield return logical;

                foreach (DependencyObject descendant in WalkCore(logical, seen))
                {
                    yield return descendant;
                }
            }
        }

        if (!(root is Visual) && !(root is System.Windows.Media.Media3D.Visual3D))
        {
            yield break;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < count; index++)
        {
            DependencyObject visual = VisualTreeHelper.GetChild(root, index);
            if (seen.Add(visual))
            {
                yield return visual;

                foreach (DependencyObject descendant in WalkCore(visual, seen))
                {
                    yield return descendant;
                }
            }
        }
    }

    private static int CountOf(string source, string fragment)
    {
        int count = 0;
        int index = 0;
        while ((index = source.IndexOf(fragment, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += fragment.Length;
        }

        return count;
    }

    private static string ReadSource(string relativePath)
    {
        string path = Path.Combine(FindRepositoryRoot(), relativePath);
        Assert.That(File.Exists(path), Is.True, $"не найден файл {relativePath}");
        return File.ReadAllText(path);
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
