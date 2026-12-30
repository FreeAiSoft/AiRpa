using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NUnit.Framework;
using RPA.Helpers;

namespace AiRpaStudio.Tests;

/// <summary>
/// Живая проверка окна аргументов WF (<c>WorkflowElementDialogWindow</c>): окно показывается по-настоящему,
/// тема приезжает по <c>Loaded</c> (хук), и снимаются фактические кисти окна, таблицы и кнопки.
/// Тест помечен <see cref="ExplicitAttribute"/>: он показывает окно, в обычных прогонах не участвует.
/// </summary>
[TestFixture]
[Explicit("Показывает настоящее окно WF-диалога — запускать вручную")]
[Apartment(ApartmentState.STA)]
public class LiveArgumentDialogProbe
{
    [Test]
    public void Live_WfDialogWindow_GetsStudioThemeOnLoaded()
    {
        WfDialogWindowTheme.Hook();

        var grid = new DataGrid { AutoGenerateColumns = true, Height = 120 };
        grid.Items.Add("строка1");
        grid.Items.Add("строка2");
        var button = new Button { Content = "OK", MinWidth = 65 };
        var panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(button);

        var window = new System.Activities.Presentation.WorkflowElementDialogWindow();
        window.Content = panel;
        window.Height = 200;
        window.MinHeight = 200;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = 40;
        window.Top = 40;

        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        try
        {
            Log("окно применено: " + WfDialogWindowTheme.IsApplied(window));
            Log("Window.Background: " + Describe(window.GetValue(Control.BackgroundProperty)));
            Log("Window.Height: " + window.Height + ", MinHeight: " + window.MinHeight);
            Log("DataGrid.Background: " + Describe(grid.Background));
            Log("DataGrid.Foreground: " + Describe(grid.Foreground));
            Log("DataGrid.HorizontalGridLinesBrush: " + Describe(grid.HorizontalGridLinesBrush));
            Log("Button.Background: " + Describe(button.Background));
            Log("Button.Foreground: " + Describe(button.Foreground));
            Log("Button.BorderBrush: " + Describe(button.BorderBrush));

            // Тень: DWM рисует её только при включённом NC rendering (DWMWA_NCRENDERING_ENABLED = 1).
            IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            int ncRendering;
            DwmGetWindowAttribute(hwnd, DwmNcRenderingEnabled, out ncRendering, sizeof(int));
            Log("DWM NC rendering (тень): " + ncRendering);

            Assert.That(WfDialogWindowTheme.IsApplied(window), Is.True, "тема обязана приехать по Loaded окна");
            Assert.That(ncRendering, Is.EqualTo(1),
                "тень вокруг окна рисует DWM — NC rendering обязан быть включён (GlassFrameThickness ненулевой)");
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Live_DialogButton_HeightAndTemplate()
    {
        // Кнопки OK/Cancel: снимаем высоту до и после темизации содержимого и смотрим, какой шаблон
        // реально применён (в диалоге неявные стили MaterialDesign глушатся, значит работает Aero2).
        var ok = new Button { Content = "OK", MinWidth = 65 };
        var cancel = new Button { Content = "Cancel", MinWidth = 65 };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        panel.Children.Add(ok);
        panel.Children.Add(cancel);

        var window = new Window
        {
            Content = panel,
            FontFamily = WfThemeStyles.Font,
            FontSize = 12,
            Width = 400,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 40,
            Top = 40
        };

        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        try
        {
            Log("--- кнопки ДО темизации содержимого");
            logButton(ok, "OK"); logBorder(ok); logText(ok);
            logButton(cancel, "Cancel"); logBorder(cancel); logText(cancel);

            WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Dark);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            Log("--- кнопки ПОСЛЕ темизации содержимого");
            logButton(ok, "OK"); logBorder(ok); logText(ok);
            logButton(cancel, "Cancel"); logBorder(cancel); logText(cancel);
        }
        finally
        {
            window.Close();
        }
    }

    private static void logButton(Button button, string name)
    {
        Log("Button[" + name + "].ActualHeight=" + button.ActualHeight
            + " Height=" + button.Height
            + " MinHeight=" + button.MinHeight
            + " Padding=" + button.Padding
            + " Template=" + (button.Template == null ? "<null>" : button.Template.GetType().Name)
            + " Style=" + (button.Style == null ? "<нет>" : button.Style.TargetType.Name)
            + " VisualRoot=" + (VisualTreeHelper.GetChildrenCount(button) > 0
                ? VisualTreeHelper.GetChild(button, 0).GetType().FullName
                : "<нет>"));
    }

    private static void logBorder(Button button)
    {
        if (VisualTreeHelper.GetChildrenCount(button) > 0 && VisualTreeHelper.GetChild(button, 0) is Border border)
        {
            Log("    Border.CornerRadius=" + border.CornerRadius
                + " BorderThickness=" + border.BorderThickness
                + " Background=" + Describe(border.Background)
                + " BorderBrush=" + Describe(border.BorderBrush));
        }
    }

    private static void logText(Button button)
    {
        foreach (TextBlock text in FindAll<TextBlock>(button))
        {
            Point topLeft = text.TranslatePoint(new Point(0, 0), button);
            Log("    Текст '" + text.Text + "': top=" + topLeft.Y.ToString("0.##")
                + " height=" + text.ActualHeight.ToString("0.##")
                + " gap_сверху=" + topLeft.Y.ToString("0.##")
                + " gap_снизу=" + (button.ActualHeight - topLeft.Y - text.ActualHeight).ToString("0.##")
                + " VCA=" + button.VerticalContentAlignment
                + " presenter=" + PresenterAlignment(button));
        }
    }

    private static string PresenterAlignment(Button button)
    {
        foreach (ContentPresenter presenter in FindAll<ContentPresenter>(button))
        {
            return presenter.VerticalAlignment + "/" + presenter.HorizontalAlignment + " margin=" + presenter.Margin;
        }

        return "<нет>";
    }

    private static System.Collections.Generic.IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        if (root == null)
        {
            yield break;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (T nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }

    [Test]
    public void Live_DialogButton_WithNativeStyleStubs()
    {
        // Условия студии: ThemeContent кладёт в ресурсы содержимого пустые неявные стили
        // (WfActivityTheme.UseNativeControlStyles), и тогда тема Aero2 к кнопке не применяется —
        // VerticalContentAlignment остаётся дефолтным (Top), текст уезжает к верхнему краю.
        var button = new Button { Content = "OK", MinWidth = 65 };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        panel.Children.Add(button);
        panel.Resources[typeof(Button)] = new Style(typeof(Button));

        var window = new Window
        {
            Content = panel,
            FontFamily = WfThemeStyles.Font,
            FontSize = 12,
            Width = 400,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 40,
            Top = 40
        };

        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        try
        {
            Log("--- кнопка с нативной заглушкой стиля ДО темизации");
            logButton(button, "OK"); logBorder(button); logText(button);

            WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Dark);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            Log("--- кнопка с нативной заглушкой стиля ПОСЛЕ темизации");
            logButton(button, "OK"); logBorder(button); logText(button);
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void Live_DialogButtonTextInk()
    {
        // Оптическое центрирование: рамка строки (line box) у Roboto включает выносные элементы, поэтому
        // «по коробке» текст может стоять ровно, а выглядеть прижатым кверху. Меряем фактические чернила
        // глифов рендером кнопки в битмап.
        var button = new Button { Content = "OK", MinWidth = 65 };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        panel.Children.Add(button);
        panel.Resources[typeof(Button)] = new Style(typeof(Button));

        var window = new Window
        {
            Content = panel,
            FontFamily = WfThemeStyles.Font,
            FontSize = 12,
            Width = 400,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 40,
            Top = 40
        };

        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        try
        {
            WfDialogWindowTheme.ThemeContent(panel, StudioPalette.Dark);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            logInk(button, "OK");
        }
        finally
        {
            window.Close();
        }
    }

    private static void logInk(Button button, string name)
    {
        int width = (int)Math.Ceiling(button.ActualWidth);
        int height = (int)Math.Ceiling(button.ActualHeight);

        RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(button);

        byte[] pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);

        int firstInk = -1;
        int lastInk = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int offset = ((y * width) + x) * 4;
                int brightness = (pixels[offset] + pixels[offset + 1] + pixels[offset + 2]) / 3;
                if (brightness > 120)
                {
                    if (firstInk < 0)
                    {
                        firstInk = y;
                    }

                    lastInk = y;
                    break;
                }
            }
        }

        Log("ЧЕРНИЛА [" + name + "]: bitmap=" + width + "x" + height
            + " ink=" + firstInk + ".." + lastInk
            + " gap_сверху=" + firstInk
            + " gap_снизу=" + (height - 1 - lastInk));
    }

    private const int DwmNcRenderingEnabled = 1;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    private static readonly string LogPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wf-dialog-live.txt");

    private static void Log(string line)
    {
        System.IO.File.AppendAllText(LogPath, line + Environment.NewLine);
    }

    private static string Describe(object value)
    {
        if (value is SolidColorBrush solid)
        {
            return solid.Color.ToString();
        }

        return value == null ? "<null>" : value.GetType().Name;
    }
}
