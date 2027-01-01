using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

using System.Windows.Media;

using NUnit.Framework;

using RPA.Helpers;

using LogControlLibrary.Controls;
using LogControlLibrary.Models;

namespace AiRpaStudio.Tests;

/// <summary>
/// Стражи контекстных меню панели «Log» (<c>LogControlLibrary\Controls\LogViewerControl.xaml</c>).
/// <para>
/// Эталон — контекстное меню WF-дизайнера (план <c>Menu_Style_Unification_Plan.md</c>, §1.2; рецепт
/// <see cref="StudioMenuTheme"/>): поверхность <c>Surface</c>, hairline <c>SeparatorStrong</c>,
/// скругление 6, padding панели 4, пункт 12/6 со скруглением подложки 4, подсветка <c>Hover</c>,
/// недоступный пункт <c>ForegroundMuted</c>, линия разделителя — токен <c>MenuSeparator</c>.
/// </para>
/// <para>
/// Зачем стражи: у ячеек строк и полей ввода WPF показывает СВОЁ меню (его строит <c>TextBoxBase</c>,
/// когда <c>ContextMenu</c> не задан) — оно рисуется шаблонами <c>MaterialDesign2.Defaults.xaml</c>
/// и выглядело чужой светлой плашкой с тенью на тёмной плите панели.
/// </para>
/// <para>
/// Панель живёт в сторонней сборке и не ссылается на <c>RPA.Helpers</c>, поэтому эталон продублирован
/// в XAML на ключах <c>Studio.*</c> (как меню панелей AvalonDock). Числа обязаны совпадать с
/// константами <see cref="StudioMenuTheme"/> — это стережёт <see cref="MenuGeometry_MatchesStudioMenuTheme"/>.
/// </para>
/// </summary>
[Apartment(ApartmentState.STA)]
public class LogPanelMenuThemeTests
{
    private const string XamlRelative = @"LogControlLibrary\Controls\LogViewerControl.xaml";
    private const string CodeRelative = @"LogControlLibrary\Controls\LogViewerControl.xaml.cs";

    private const string CellMenuKey = "LogCellContextMenu";
    private const string InputMenuKey = "LogTextContextMenu";
    private const string MenuStyleKey = "LogMenuContextMenuStyle";
    private const string ItemStyleKey = "LogMenuItemStyle";
    private const string SeparatorStyleKey = "LogMenuSeparatorStyle";

    // --- Стражи по исходникам ---

    [Test]
    public void Xaml_DeclaresStudioMenuStylesAndBothMenus()
    {
        string xaml = WithoutComments(Read(XamlRelative));

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Contain($"x:Key=\"{MenuStyleKey}\" TargetType=\"ContextMenu\""),
                "у меню панели обязан быть свой стиль рамки: неявный стиль MaterialDesign рисует светлую плашку с тенью");
            Assert.That(xaml, Does.Contain($"x:Key=\"{ItemStyleKey}\" TargetType=\"MenuItem\""),
                "пункт меню — свой шаблон (подсветка MaterialDesign строится от Foreground и даёт белое по белому)");
            Assert.That(xaml, Does.Contain($"x:Key=\"{SeparatorStyleKey}\" TargetType=\"Separator\""),
                "разделитель меню — своя линия токена MenuSeparator");
            Assert.That(xaml, Does.Contain($"x:Key=\"{CellMenuKey}\""), "нет меню ячеек строки лога");
            Assert.That(xaml, Does.Contain($"x:Key=\"{InputMenuKey}\""), "нет меню полей ввода панели");
        });
    }

    [Test]
    public void Xaml_MenuPanelAndItemUseStudioTokens()
    {
        string xaml = WithoutComments(Read(XamlRelative));
        string menuStyle = Slice(xaml, $"x:Key=\"{MenuStyleKey}\"", $"x:Key=\"{ItemStyleKey}\"");
        string itemStyle = Slice(xaml, $"x:Key=\"{ItemStyleKey}\"", $"x:Key=\"{SeparatorStyleKey}\"");
        string separatorStyle = Slice(xaml, $"x:Key=\"{SeparatorStyleKey}\"", $"x:Key=\"{CellMenuKey}\"");

        Assert.Multiple(() =>
        {
            Assert.That(menuStyle, Does.Contain("<Setter Property=\"HasDropShadow\" Value=\"False\"/>"),
                "тень даёт светлый прямоугольник поверх тёмной темы — панель приподнята hairline-рамкой");
            Assert.That(menuStyle, Does.Contain("Background=\"{DynamicResource Studio.Surface}\""),
                "поверхность меню — плита панели Studio.Surface");
            Assert.That(menuStyle, Does.Contain("BorderBrush=\"{DynamicResource Studio.SeparatorStrong}\""),
                "рамка меню — hairline палитры");
            Assert.That(menuStyle, Does.Contain("IsItemsHost=\"True\""),
                "своя панель пунктов: без IsItemsHost ItemsPresenter не рисует пункты вовсе");

            Assert.That(itemStyle, Does.Contain("Property=\"Background\" Value=\"Transparent\""),
                "подложку пункта рисует шаблон, а не чужой стиль");
            Assert.That(itemStyle, Does.Contain("Value=\"{DynamicResource Studio.Hover}\""),
                "наведение и клавиатурная подсветка — Hover палитры");
            Assert.That(itemStyle, Does.Contain("Value=\"{DynamicResource Studio.ForegroundMuted}\""),
                "недоступный пункт — приглушённый текст палитры, а не системный серый");
            Assert.That(itemStyle, Does.Not.Contain("Opacity"),
                "недоступный пункт гасится цветом (ForegroundMuted), а не прозрачностью");

            Assert.That(separatorStyle, Does.Contain("{DynamicResource Studio.MenuSeparator}"),
                "линия разделителя — токен MenuSeparator (светлее обычных hairline), а не Studio.Separator");
        });
    }

    [Test]
    public void MenuGeometry_MatchesStudioMenuTheme()
    {
        string xaml = WithoutComments(Read(XamlRelative));
        string menuStyle = Slice(xaml, $"x:Key=\"{MenuStyleKey}\"", $"x:Key=\"{ItemStyleKey}\"");
        string itemStyle = Slice(xaml, $"x:Key=\"{ItemStyleKey}\"", $"x:Key=\"{SeparatorStyleKey}\"");

        Assert.Multiple(() =>
        {
            Assert.That(menuStyle, Does.Contain($"CornerRadius=\"{StudioMenuTheme.MenuCornerRadius:0}\""),
                "скругление рамки меню разошлось с эталоном StudioMenuTheme.MenuCornerRadius");
            Assert.That(menuStyle, Does.Contain($"Padding=\"{StudioMenuTheme.MenuPadding:0}\""),
                "padding рамки меню разошёлся с эталоном StudioMenuTheme.MenuPadding");
            Assert.That(
                itemStyle,
                Does.Contain(
                    $"Value=\"{StudioMenuTheme.ItemPaddingHorizontal:0},{StudioMenuTheme.ItemPaddingVertical:0}," +
                    $"{StudioMenuTheme.ItemPaddingHorizontal:0},{StudioMenuTheme.ItemPaddingVertical:0}\""),
                "padding пункта разошёлся с эталоном StudioMenuTheme (12 / 6)");
            Assert.That(itemStyle, Does.Contain($"CornerRadius=\"{StudioMenuTheme.ItemCornerRadius:0}\""),
                "скругление подложки пункта разошлось с эталоном StudioMenuTheme.ItemCornerRadius");
            Assert.That(itemStyle, Does.Contain($"Margin=\"{StudioMenuTheme.GestureMargin:0},0,0,0\""),
                "отступ колонки жестов разошёлся с эталоном StudioMenuTheme.GestureMargin");
            Assert.That(itemStyle, Does.Contain($"Value=\"{WfThemeStyles.FontSize:0}\""),
                "кегль пункта разошёлся с эталоном WfThemeStyles.FontSize");
        });
    }

    [Test]
    public void Xaml_TextFieldsUseStudioMenusInsteadOfSystemOne()
    {
        string xaml = WithoutComments(Read(XamlRelative));
        string cellStyle = Slice(xaml, "x:Key=\"LogCellTextBoxStyle\"", "x:Key=\"LogStretchedToggleButtonStyle\"");
        string inputStyle = Slice(xaml, "x:Key=\"LogInputTextBoxStyle\"", "x:Key=\"LogCheckBoxStyle\"");
        string cellMenu = Slice(xaml, $"x:Key=\"{CellMenuKey}\"", "</ContextMenu>");
        string inputMenu = Slice(xaml, $"x:Key=\"{InputMenuKey}\"", "</ContextMenu>");

        Assert.Multiple(() =>
        {
            Assert.That(cellStyle, Does.Contain($"Property=\"ContextMenu\" Value=\"{{StaticResource {CellMenuKey}}}\""),
                "ячейки строки обязаны задавать своё меню: иначе TextBoxBase строит системное (белое) меню");
            Assert.That(inputStyle, Does.Contain($"Property=\"ContextMenu\" Value=\"{{StaticResource {InputMenuKey}}}\""),
                "поля ввода (поиск, «Макс. записей») обязаны задавать своё меню");

            Assert.That(cellMenu, Does.Not.Contain("ItemContainerStyle"),
                "ItemContainerStyle с TargetType=MenuItem роняет открытие меню на разделителе (свой контейнер): " +
                "стиль пункта задаётся каждому пункту явно");
            Assert.That(CountOf(cellMenu, "Style=\"{StaticResource " + ItemStyleKey + "}\""), Is.GreaterThanOrEqualTo(3),
                "каждый пункт меню ячеек обязан получить эталонный стиль пункта");
            Assert.That(cellMenu, Does.Contain($"Style=\"{{StaticResource {SeparatorStyleKey}}}\""),
                "разделитель меню обязан получить стиль разделителя");
            Assert.That(cellMenu, Does.Contain("ApplicationCommands.Copy"),
                "«Копировать» — штатная команда TextBox (работает с выделением)");
            Assert.That(cellMenu, Does.Contain("ApplicationCommands.SelectAll"),
                "«Выделить всё» — штатная команда TextBox");
            Assert.That(cellMenu, Does.Contain("PlacementTarget"), "команда ячейки нацелена на текстовое поле, где открыли меню");
            Assert.That(cellMenu, Does.Contain("CopyAllLogsCommand"),
                "«Копировать всё» — та же команда, что у кнопки панели");

            Assert.That(inputMenu, Does.Contain("ApplicationCommands.Cut"), "«Вырезать» — штатная команда поля ввода");
            Assert.That(inputMenu, Does.Contain("ApplicationCommands.Paste"), "«Вставить» — штатная команда поля ввода");
        });
    }

    [Test]
    public void Sources_CellMenuGetsViewModelForItsCommands()
    {
        string code = Read(CodeRelative);

        Assert.Multiple(() =>
        {
            Assert.That(MethodBody(code, "private void BindMenuDataContext()"),
                Does.Contain("SetBinding("),
                "меню — ресурс и живёт в popup вне дерева панели: DataContext (команды ViewModel) ему нужен явно");
            Assert.That(MethodBody(code, "public LogViewerControl()"),
                Does.Contain("BindMenuDataContext()"),
                "привязка команд меню обязана ставиться в конструкторе панели");
        });
    }

    [Test]
    public void Xaml_ComboDropdownMatchesStudioMenuGeometry()
    {
        string xaml = WithoutComments(Read(XamlRelative));
        string comboStyle = Slice(xaml, "x:Key=\"LogComboBoxStyle\"", "x:Key=\"LogInputTextBoxStyle\"");
        string comboItemStyle = Slice(xaml, "x:Key=\"LogComboBoxItemStyle\"", "x:Key=\"LogComboBoxStyle\"");

        Assert.Multiple(() =>
        {
            Assert.That(comboStyle, Does.Contain($"CornerRadius=\"{StudioMenuTheme.MenuCornerRadius:0}\""),
                "скругление выпадающего списка фильтра разошлось с эталоном меню студии");
            Assert.That(comboStyle, Does.Contain($"Padding=\"{StudioMenuTheme.MenuPadding:0}\""),
                "padding выпадающего списка фильтра разошёлся с эталоном меню студии");
            Assert.That(comboItemStyle,
                Does.Contain($"Property=\"Padding\" Value=\"{StudioMenuTheme.ItemPaddingHorizontal:0},{StudioMenuTheme.ItemPaddingVertical:0}\""),
                "padding пункта выпадающего списка разошёлся с эталоном меню (12 / 6)");
            Assert.That(comboItemStyle, Does.Contain($"CornerRadius=\"{StudioMenuTheme.ItemCornerRadius:0}\""),
                "скругление подложки пункта списка разошлось с эталоном меню (4)");
        });
    }

    [Test]
    public void Hosted_ComboDropdownMatchesStudioMenuGeometry()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            ComboBox combo = Descendants<ComboBox>(control).FirstOrDefault();
            Assert.That(combo, Is.Not.Null, "не найден фильтр по виду лога");

            combo.ApplyTemplate();
            combo.IsDropDownOpen = true;
            Pump();
            Pump();

            var popup = combo.Template.FindName("PART_Popup", combo) as Popup;
            var plate = popup?.Child as Border;
            var item = Descendants<ComboBoxItem>(popup?.Child).FirstOrDefault();

            try
            {
                Assert.That(plate, Is.Not.Null, "у выпадающего списка нет плиты");
                Assert.That(item, Is.Not.Null, "в выпадающем списке нет пунктов");

                Border itemPlate = Descendants<Border>(item).FirstOrDefault();

                Assert.Multiple(() =>
                {
                    Assert.That(ColorOf(plate.Background), Is.EqualTo(palette.Surface),
                        "плита выпадающего списка не на палитре");
                    Assert.That(ColorOf(plate.BorderBrush), Is.EqualTo(palette.SeparatorStrong),
                        "рамка выпадающего списка — hairline палитры");
                    Assert.That(plate.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.MenuCornerRadius)),
                        "скругление выпадающего списка — как у меню студии");
                    Assert.That(plate.Padding, Is.EqualTo(new Thickness(StudioMenuTheme.MenuPadding)),
                        "padding выпадающего списка — как у меню студии");
                    Assert.That(itemPlate, Is.Not.Null, "у пункта списка нет подложки");
                    Assert.That(itemPlate.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.ItemCornerRadius)),
                        "скругление подложки пункта списка — как у пункта меню");
                    Assert.That(item.Padding,
                        Is.EqualTo(new Thickness(
                            StudioMenuTheme.ItemPaddingHorizontal,
                            StudioMenuTheme.ItemPaddingVertical,
                            StudioMenuTheme.ItemPaddingHorizontal,
                            StudioMenuTheme.ItemPaddingVertical)),
                        "padding пункта списка — как у пункта меню (12 / 6)");
                });
            }
            finally
            {
                combo.IsDropDownOpen = false;
                Pump();
            }
        }
        finally
        {
            window?.Close();
        }
    }
    [Test]
    public void Sources_RightClickMovesFocusIntoField()
    {
        string code = Read(CodeRelative);

        Assert.Multiple(() =>
        {
            Assert.That(MethodBody(code, "private void OnTextContextMenuOpening(object sender, ContextMenuEventArgs e)"),
                Does.Contain("Focus()"),
                "правый клик обязан переносить фокус в поле: штатные команды TextBox доступны только полю с фокусом");
            Assert.That(MethodBody(code, "public LogViewerControl()"),
                Does.Contain("ContextMenuOpeningEvent"),
                "обработчик правого клика обязан подключаться в конструкторе панели");
        });
    }
    // --- Правый клик: фокус в поле и доступность пунктов ---

    [Test]
    public void Hosted_SearchFieldRightClickMakesItsMenuItemsAvailable()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            TextBox field = FindTextBox(control, readOnly: false);
            ContextMenu menu = field.ContextMenu;

            Assert.That(menu, Is.Not.Null, "у поля ввода нет своего меню");

            // Так WPF и поднимает меню перед показом (ContextMenuService.ContextMenuOpening).
            RaiseContextMenuOpening(field);
            Pump();

            Assert.That(field.IsKeyboardFocusWithin, Is.True,
                "правый клик обязан переносить фокус в поле: без фокуса все пункты меню «Вырезать/Копировать/" +
                "Вставить/Выделить всё» недоступны (серые) — меню выглядит нерабочим");

            field.Text = "первая строка лога";
            field.Select(0, 5);
            CommandManager.InvalidateRequerySuggested();
            Pump();

            OpenMenu(menu, field);

            List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(items.Single(item => Equals(item.Header, "Копировать")).IsEnabled, Is.True,
                    "«Копировать» доступно при выделенном тексте");
                Assert.That(items.Single(item => Equals(item.Header, "Вставить")).IsEnabled, Is.True,
                    "«Вставить» доступно в поле ввода");
                Assert.That(items.Single(item => Equals(item.Header, "Выделить всё")).IsEnabled, Is.True,
                    "«Выделить всё» доступно в поле ввода");
            });

            CloseMenu(menu);
        }
        finally
        {
            window?.Close();
        }
    }

    [Test]
    public void Hosted_CellRightClickMakesCopyAvailable()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            TextBox cell = FindTextBox(control, readOnly: true);
            ContextMenu menu = cell.ContextMenu;

            RaiseContextMenuOpening(cell);
            Pump();

            Assert.That(cell.IsKeyboardFocusWithin, Is.True,
                "правый клик по ячейке обязан переносить фокус в неё: иначе «Копировать» недоступно");

            cell.SelectAll();
            CommandManager.InvalidateRequerySuggested();
            Pump();

            OpenMenu(menu, cell);

            List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(items.Single(item => Equals(item.Header, "Копировать")).IsEnabled, Is.True,
                    "«Копировать» доступно при выделенном тексте ячейки");
                Assert.That(items.Single(item => Equals(item.Header, "Копировать всё")).IsEnabled, Is.True,
                    "«Копировать всё» — команда панели, доступна всегда, когда есть строки");
            });

            CloseMenu(menu);
        }
        finally
        {
            window?.Close();
        }
    }



    // --- Живая раскладка ---


    // --- Живая раскладка ---

    [Test]
    public void Hosted_CellMenuIsStudioMenu()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            TextBox cell = FindTextBox(control, readOnly: true);
            ContextMenu menu = cell.ContextMenu;

            Assert.That(menu, Is.Not.Null, "у ячейки строки нет своего меню: откроется системное");

            OpenMenu(menu, cell);

            Border plate = MenuPlate(menu);
            List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();
            List<Separator> separators = menu.Items.OfType<Separator>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(menu.HasDropShadow, Is.False, "тень меню даёт светлый прямоугольник поверх тёмной темы");
                Assert.That(ColorOf(plate.Background), Is.EqualTo(palette.Surface),
                    "поверхность меню осталась чужой: не палитра студии");
                Assert.That(ColorOf(plate.BorderBrush), Is.EqualTo(palette.SeparatorStrong),
                    "рамка меню — hairline SeparatorStrong");
                Assert.That(plate.BorderThickness, Is.EqualTo(new Thickness(1)));
                Assert.That(plate.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.MenuCornerRadius)),
                    "скругление панели меню — как у меню дизайнера");
                Assert.That(plate.Padding, Is.EqualTo(new Thickness(StudioMenuTheme.MenuPadding)),
                    "padding панели меню — как у меню дизайнера");

                Assert.That(items, Is.Not.Empty, "в меню ячеек нет пунктов");
                Assert.That(separators, Is.Not.Empty, "в меню ячеек нет разделителя");

                foreach (MenuItem item in items)
                {
                    Border itemPlate = ItemPlate(item);
                    Assert.That(itemPlate.CornerRadius, Is.EqualTo(new CornerRadius(StudioMenuTheme.ItemCornerRadius)),
                        $"скругление подложки пункта «{item.Header}» не эталонное");
                    Assert.That(itemPlate.Padding,
                        Is.EqualTo(new Thickness(
                            StudioMenuTheme.ItemPaddingHorizontal,
                            StudioMenuTheme.ItemPaddingVertical,
                            StudioMenuTheme.ItemPaddingHorizontal,
                            StudioMenuTheme.ItemPaddingVertical)),
                        $"padding пункта «{item.Header}» не эталонный (12 / 6)");
                    Assert.That(ColorOf(item.Foreground),
                        Is.AnyOf(palette.Foreground, palette.ForegroundMuted),
                        $"текст пункта «{item.Header}» не на палитре: чужой шаблон оставил свои цвета");
                }
                Assert.That(TextColors(items), Is.SubsetOf(new[] { palette.Foreground, palette.ForegroundMuted }),
                    "буквы пунктов не на палитре: чужой шаблон оставил свои цвета");
                Assert.That(GestureColors(items), Is.All.EqualTo(palette.ForegroundMuted),
                    "жесты клавиатуры — приглушённый текст палитры");
                Assert.That(separators.All(separator => ColorOf(LineOf(separator).Background) == palette.MenuSeparator),
                    Is.True, "линия разделителя обязана быть токеном MenuSeparator");

                Assert.That(menu.DataContext, Is.SameAs(control.ViewModel),
                    "меню ячеек обязано видеть ViewModel: иначе «Копировать всё» не находит команду");
                MenuItem copyAll = items.Single(item => Equals(item.Header, "Копировать всё"));
                Assert.That(copyAll.Command, Is.SameAs(control.ViewModel.CopyAllLogsCommand),
                    "«Копировать всё» не привязано к команде панели");
                Assert.That(copyAll.IsEnabled, Is.True, "доступный пункт обязан быть включён");
                Assert.That(ColorOf(copyAll.Foreground), Is.EqualTo(palette.Foreground),
                    "доступный пункт обязан быть основным цветом текста палитры");
            });

            CloseMenu(menu);
        }
        finally
        {
            window?.Close();
        }
    }

    [Test]
    public void Hosted_CellMenuFollowsThemeSwitch()
    {
        StudioThemeColors dark = StudioPalette.Dark;
        StudioThemeColors light = StudioPalette.Light;

        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, dark);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            TextBox cell = FindTextBox(control, readOnly: true);
            ContextMenu menu = cell.ContextMenu;
            OpenMenu(menu, cell);

            Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(dark.Surface));

            // Смена темы при открытом меню: кисти обязаны прийти из палитры, а не из снимка тёмных значений.
            StudioBrushes.ApplyPalette(resources, light);
            Pump();
            Pump();

            List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(light.Surface),
                    "плита меню не перешла на светлую палитру");
                Assert.That(ColorOf(MenuPlate(menu).BorderBrush), Is.EqualTo(light.SeparatorStrong),
                    "рамка меню не перешла на светлую палитру");
                Assert.That(
                    items.All(item => ColorOf(item.Foreground) == light.Foreground
                        || ColorOf(item.Foreground) == light.ForegroundMuted),
                    Is.True, "текст пунктов не перешёл на светлую палитру");
                Assert.That(
                    ColorOf(items.Single(item => Equals(item.Header, "Копировать всё")).Foreground),
                    Is.EqualTo(light.Foreground), "доступный пункт обязан быть основным цветом текста светлой темы");
                Assert.That(
                    menu.Items.OfType<Separator>().All(separator => ColorOf(LineOf(separator).Background) == light.MenuSeparator),
                    Is.True, "линия разделителя не перешла на светлую палитру");
            });

            CloseMenu(menu);
        }
        finally
        {
            window?.Close();
        }
    }

    [Test]
    public void Hosted_InputFieldsUseStudioMenuWithStandardCommands()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            TextBox field = FindTextBox(control, readOnly: false);
            ContextMenu menu = field.ContextMenu;

            Assert.That(menu, Is.Not.Null, "у поля ввода нет своего меню: откроется системное с чужим шаблоном");

            OpenMenu(menu, field);

            List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();

            Assert.Multiple(() =>
            {
                Assert.That(ColorOf(MenuPlate(menu).Background), Is.EqualTo(palette.Surface),
                    "плита меню поля ввода не на палитре");
                Assert.That(items.Select(item => item.Command), Is.EquivalentTo(new[]
                {
                    ApplicationCommands.Cut,
                    ApplicationCommands.Copy,
                    ApplicationCommands.Paste,
                    ApplicationCommands.SelectAll
                }), "состав меню поля ввода — штатные команды TextBox");
                Assert.That(items.All(item => item.CommandTarget == field || item.CommandTarget == null), Is.True,
                    "команды меню обязаны быть нацелены на поле ввода, где открыли меню");
                Assert.That(
                    menu.Items.OfType<Separator>().All(separator => ColorOf(LineOf(separator).Background) == palette.MenuSeparator),
                    Is.True, "разделитель меню поля ввода — токен MenuSeparator");
            });

            CloseMenu(menu);
        }
        finally
        {
            window?.Close();
        }
    }

    // --- AgentToolkit: меню панели обязано переживать подмену (TextBoxContextMenuTheme) ---

    [Test]
    public void Xaml_LogFieldsSetTheirMenuAsAttribute()
    {
        string xaml = WithoutComments(Read(XamlRelative));

        Assert.Multiple(() =>
        {
            Assert.That(xaml, Does.Contain($"<TextBox ContextMenu=\"{{StaticResource {InputMenuKey}}}\" Text=\"{{Binding SearchText"),
                "поле поиска обязано задавать меню атрибутом (а не только сеттером стиля): сеттер локального значения не создаёт");
            Assert.That(xaml, Does.Contain($"<TextBox ContextMenu=\"{{StaticResource {InputMenuKey}}}\" Text=\"{{Binding MaxDisplayedEntries"),
                "поле «Макс. записей» обязано задавать меню атрибутом");
            Assert.That(xaml, Does.Contain($"<TextBox ContextMenu=\"{{StaticResource {CellMenuKey}}}\" Text=\"{{Binding Timestamp"),
                "ячейка времени обязана задавать меню атрибутом");
            Assert.That(xaml, Does.Contain($"<TextBox ContextMenu=\"{{StaticResource {CellMenuKey}}}\" Text=\"{{Binding Level}}\""),
                "ячейка уровня обязана задавать меню атрибутом");
            Assert.That(xaml, Does.Contain($"<TextBox ContextMenu=\"{{StaticResource {CellMenuKey}}}\" Text=\"{{Binding Message}}\""),
                "ячейка сообщения обязана задавать меню атрибутом");
        });
    }

    [Test]
    public void Sources_RightClickRestoresStudioMenuWhenForeignThemeReplacesIt()
    {
        string code = Read(CodeRelative);

        Assert.Multiple(() =>
        {
            Assert.That(MethodBody(code, "private void OnTextContextMenuOpening(object sender, ContextMenuEventArgs e)"),
                Does.Contain("EnsureStudioMenu(field)"),
                "перед показом меню поле обязано получить наше меню заново: обработчик класса AgentToolkit " +
                "(Agent.Toolkit.Wpf.Theming.TextBoxContextMenuTheme) вызывается раньше экземплярного и уже " +
                "подменяет меню своим");
            Assert.That(MethodBody(code, "private void EnsureStudioMenu(TextBox field)"),
                Does.Contain("ReadLocalValue"),
                "стрижень возврата — ReadLocalValue(ContextMenuProperty): именно по нему тулкит решает, " +
                "подменять ли меню, поэтому наше меню обязано стать локальным значением поля");
        });
    }

    [Test]
    public void Hosted_SearchFieldMenuIsLocalValue()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            TextBox input = FindTextBox(control, readOnly: false);

            Assert.That(input.ReadLocalValue(FrameworkElement.ContextMenuProperty),
                Is.SameAs(control.FindResource(InputMenuKey)),
                "у поля ввода меню обязано быть локальным значением поля: иначе обработчик класса AgentToolkit " +
                "(TextBoxContextMenuTheme) подменит его своим — три пункта «Вырезать/Копировать/Вставить» " +
                "на палитре тулкита (Theme.Panel #252526, Theme.Border #3F3F46)");
        }
        finally
        {
            window?.Close();
        }
    }

    [Test]
    public void Hosted_CellMenuSurvivesAgentToolkitOverride()
    {
        StudioThemeColors palette = StudioPalette.Dark;
        var resources = new ResourceDictionary();
        StudioBrushes.ApplyPalette(resources, palette);
        StudioFonts.Apply(resources);

        Window window = null;

        try
        {
            LogViewerControl control = HostInWindow(resources, out window);
            AddLogs(control);

            TextBox cell = FindTextBox(control, readOnly: true);

            // Так ведёт себя обработчик класса AgentToolkit: у ячейки DataTemplate значение атрибута —
            // шаблонное (не локальное), поэтому ReadLocalValue(ContextMenuProperty) пусто и тулкит ставит
            // своё меню (три пункта Cut/Copy/Paste) уже локальным значением.
            var foreign = new ContextMenu();
            foreign.Items.Add(new MenuItem { Header = "Вырезать" });
            cell.ContextMenu = foreign;

            // WPF поднимает ContextMenuOpening до показа меню — как и при живом правом клике.
            RaiseContextMenuOpening(cell);
            Pump();

            Assert.That(cell.ContextMenu, Is.SameAs(control.FindResource(CellMenuKey)),
                "меню ячейки обязано вернуться к нашему перед показом: иначе вместо меню панели открывается " +
                "меню AgentToolkit (Вырезать/Копировать/Вставить, палитра тулкита)");
        }
        finally
        {
            window?.Close();
        }
    }

        // --- Инфраструктура ---

    private static LogViewerControl HostInWindow(ResourceDictionary resources, out Window window)
    {
        var control = new LogViewerControl();

        window = new Window
        {
            Width = 900,
            Height = 320,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            Left = -3000,
            Top = -3000,
            ShowActivated = false,
            Resources = resources,
            Content = control
        };

        window.Show();
        Pump();
        control.UpdateLayout();
        Pump();
        return control;
    }

    private static void AddLogs(LogViewerControl control)
    {
        control.AddLog(LogLevel.Info, "первая строка лога");
        control.AddLog(LogLevel.Error, "вторая строка лога");
        Pump();
        control.UpdateLayout();
        Pump();
    }

    /// <summary>Текстовое поле панели: ячейка строки (<c>IsReadOnly</c>) или поле ввода (поиск).</summary>
    private static TextBox FindTextBox(DependencyObject root, bool readOnly)
    {
        TextBox field = Descendants<TextBox>(root).FirstOrDefault(box => box.IsReadOnly == readOnly);

        Assert.That(field, Is.Not.Null,
            readOnly ? "не найдена ячейка строки лога" : "не найдено поле ввода панели");
        return field;
    }

    /// <summary>
    /// Поднимает <see cref="FrameworkElement.ContextMenuOpeningEvent"/> так же, как это делает WPF перед показом
    /// меню по правому клику. Конструктор аргументов в WPF внутренний, поэтому — рефлексией.
    /// </summary>
    private static void RaiseContextMenuOpening(UIElement target)
    {
        System.Reflection.ConstructorInfo ctor = typeof(ContextMenuEventArgs).GetConstructor(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            null,
            new[] { typeof(object), typeof(bool) },
            null);
        Assert.That(ctor, Is.Not.Null, "в WPF изменился внутренний конструктор ContextMenuEventArgs");

        var args = (ContextMenuEventArgs)ctor.Invoke(new object[] { target, false });
        typeof(RoutedEventArgs)
            .GetProperty("RoutedEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Public)
            ?.SetValue(args, FrameworkElement.ContextMenuOpeningEvent);

        target.RaiseEvent(args);
    }

    private static void OpenMenu(ContextMenu menu, UIElement target)
    {
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Center;
        menu.IsOpen = true;
        Pump();
        Pump();

        // В тесте нет ввода (мышь/клавиатура), поэтому WPF сам не перезапросит CanExecute команд и
        // пункты остаются в состоянии «недоступен» с первой оценки. В живом окне запрос делает ввод.
        CommandManager.InvalidateRequerySuggested();
        Pump();
        Pump();
        Pump();
        Pump();
    }

    private static void CloseMenu(ContextMenu menu)
    {
        menu.IsOpen = false;
        Pump();
    }

    /// <summary>Рамка меню: часть шаблона по имени эталона (<see cref="StudioMenuTheme.MenuBorderPartName"/>).</summary>
    private static Border MenuPlate(ContextMenu menu)
    {
        if (menu.Template?.FindName(StudioMenuTheme.MenuBorderPartName, menu) is Border named)
        {
            return named;
        }

        Border root = Descendants<Border>(menu).FirstOrDefault();
        Assert.That(root, Is.Not.Null, "шаблон меню не отрисован: у меню нет ни фона, ни рамки");
        return root;
    }

    private static Border ItemPlate(MenuItem item)
    {
        if (item.Template?.FindName(StudioMenuTheme.MenuItemBorderPartName, item) is Border named)
        {
            return named;
        }

        Border root = Descendants<Border>(item).FirstOrDefault();
        Assert.That(root, Is.Not.Null, $"у пункта «{item.Header}» нет рамки: шаблон чужой");
        return root;
    }

    /// <summary>Линия разделителя: корневая рамка применённого шаблона <see cref="Separator"/>.</summary>
    private static Border LineOf(Separator separator)
    {
        Border line = Descendants<Border>(separator).FirstOrDefault();

        Assert.That(line, Is.Not.Null, "у разделителя нет линии: шаблон чужой или ещё не применён");
        return line;
    }

    private static List<Color> TextColors(IEnumerable<MenuItem> items)
    {
        List<TextBlock> texts = items
            .SelectMany(item => Descendants<TextBlock>(item))
            .Where(text => !string.IsNullOrEmpty(text.Text) && !IsGestureText(text))
            .ToList();

        Assert.That(texts, Is.Not.Empty, "текст пунктов меню не отрисован");
        return texts.Select(text => ColorOf(text.Foreground)).Distinct().ToList();
    }

    private static List<Color> GestureColors(IEnumerable<MenuItem> items)
    {
        return items
            .SelectMany(item => Descendants<TextBlock>(item))
            .Where(IsGestureText)
            .Select(text => ColorOf(text.Foreground))
            .Distinct()
            .ToList();
    }

    private static bool IsGestureText(TextBlock text)
    {
        return text.Text != null && text.Text.IndexOf("Ctrl+", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static Color ColorOf(Brush brush)
    {
        Assert.That(brush, Is.InstanceOf<SolidColorBrush>(), "ожидалась однотонная кисть");
        return ((SolidColorBrush)brush).Color;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root == null)
        {
            yield break;
        }

        int count = root is Visual ? VisualTreeHelper.GetChildrenCount(root) : 0;
        for (int index = 0; index < count; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T typed)
            {
                yield return typed;
            }

            foreach (T nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static void Pump()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static string Slice(string source, string from, string to)
    {
        int start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"не найден фрагмент «{from}»");

        int end = source.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.That(end, Is.GreaterThan(start), $"не найден конец фрагмента «{to}»");

        return source.Substring(start, end - start + to.Length);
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

    private static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"не найдена сигнатура «{signature}»");

        int open = source.IndexOf('{', start + signature.Length);
        Assert.That(open, Is.GreaterThan(start), $"не найдено тело «{signature}»");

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

        Assert.Fail($"не закрыто тело «{signature}»");
        return string.Empty;
    }

    private static string WithoutComments(string xaml)
    {
        return System.Text.RegularExpressions.Regex.Replace(xaml, "<!--.*?-->", string.Empty,
            System.Text.RegularExpressions.RegexOptions.Singleline);
    }

    private static string Read(string relativePath)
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
