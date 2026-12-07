using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using NUnit.Framework;
using RPA.Controls;
using RPA.Logging;
using RPA.Models;

namespace AiRpaStudio.Tests.Design;

/// <summary>
/// Baseline measurement for opening the built-in code/XAML editor (step 7.1 of
/// EditorStartup_Optimization_Plan.md). Runs on the STA DesignerTestHost and exercises the real
/// hot path: CodeDocument.Load (file read), CodeEditorView construction, LoadDocument
/// (editor.Text + highlighting + folding) and the first render, with OpenDocumentTimer marks
/// collected via a sink. The headline metric is "click -> text visible": from the moment the file
/// open is requested until the editor's Loaded event (text actually on screen).
/// </summary>
[TestFixture]
public class EditorOpenBenchmarkTests
{
    [Test]
    public void MeasureBaseline()
    {
        DesignerTestHost host = DesignerTestHost.Shared;

        List<string> lines = host.Invoke(() =>
        {
            var report = new List<string>();
            string fixtures = FindFixtures();

            string[] files = Directory.GetFiles(fixtures)
                .Where(f => f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                var marks = new List<string>();
                OpenDocumentTimer.ResetForTests();
                OpenDocumentTimer.Attach(line => marks.Add(line));

                // «Клик»: момент запроса открытия (эквивалент входа в Main.CmdOpenInCodeEditor).
                var clickToVisible = Stopwatch.StartNew();
                OpenDocumentTimer.Begin("EditorBench: клик по " + fileName);

                // 1) Чтение файла — как Main.CmdOpenInCodeEditor -> CodeDocument.Load.
                CodeDocument doc = CodeDocument.Load(file);

                // 2) Создание и наполнение редактора — как MainView.AddCodeDocumentTab.
                var view = new CodeEditorView();
                view.LoadDocument(doc);

                // 3) Вставка в визуальное дерево (аналог вкладки) и первый рендер.
                long visibleMs = ShowAndCaptureLoaded(view, host, clickToVisible);
                clickToVisible.Stop();

                report.Add("=== " + fileName + " (" + new FileInfo(file).Length + " bytes) ===");
                report.AddRange(marks);
                report.Add("HEADLINE клик -> текст виден: " + visibleMs + " ms");
                report.Add(string.Empty);
            }

            return report;
        });

        string output = Path.Combine(FindRepoRoot(), "tools", "editor-perf-fixtures", "editor_open_benchmark_before.txt");
        File.WriteAllLines(output, lines);

        foreach (string line in lines)
        {
            Console.WriteLine(line);
        }

        Assert.Pass("Baseline written to " + output);
    }

    /// <summary>
    /// Показывает редактор в окне и возвращает время до первого Loaded (текст фактически на экране).
    /// </summary>
    private static long ShowAndCaptureLoaded(FrameworkElement view, DesignerTestHost host, Stopwatch clickToVisible)
    {
        bool fired = false;
        long visibleMs = -1;
        RoutedEventHandler onLoaded = null;
        onLoaded = (s, e) =>
        {
            view.Loaded -= onLoaded;
            fired = true;
            visibleMs = clickToVisible.ElapsedMilliseconds;
            OpenDocumentTimer.Mark("EditorBench: текст виден (Loaded)");
        };
        view.Loaded += onLoaded;

        Window window = new Window
        {
            Content = view,
            Width = 1200,
            Height = 900,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
            Left = -10000,
            Top = -10000
        };

        window.Show();
        host.Pump(TimeSpan.FromMilliseconds(250));

        if (!fired)
        {
            view.UpdateLayout();
            host.Pump(TimeSpan.FromMilliseconds(150));
        }

        window.Close();
        return visibleMs;
    }

    private static string FindFixtures()
    {
        string root = FindRepoRoot();
        string dir = Path.Combine(root, "tools", "editor-perf-fixtures");

        if (!Directory.Exists(dir))
        {
            Assert.Ignore("fixtures not found: tools/editor-perf-fixtures (run tools/Generate-EditorPerfFiles.ps1)");
        }

        return dir;
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AiRpa.sln")))
        {
            directory = directory.Parent;
        }

        Assert.That(directory, Is.Not.Null, "repository root not found (AiRpa.sln)");
        return directory.FullName;
    }
}