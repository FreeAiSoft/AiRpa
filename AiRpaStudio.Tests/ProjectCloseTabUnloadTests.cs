using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RPA.Core;
using RPA.Enums;
using RPA.Models;

namespace AiRpaStudio.Tests;

/// <summary>
/// Баг «при открытии/создании проекта все вкладки редактора должны закрываться, а они остаются».
/// <para>
/// Закрытие проекта — это выгрузка: вкладки закрываются <b>явно</b>
/// (<c>Main.CloseProjectCore</c> → <c>MainView.CloseAllDocumentTabs</c> →
/// <see cref="DocumentTabsCloseCoordinator.CloseAll"/>), модели очищаются после этого, а буферы
/// документов не стэшатся (судьбой правок уже распорядился диалог «Сохранить / Сохранить в буфер /
/// Отмена»). Восстановление сессии при открытии/создании проекта обязано читать только сессию
/// открываемого проекта: сессия предыдущего возвращать свои вкладки не имеет права.
/// </para>
/// <para>
/// Часть проверок — поведенческие (реальная модель <c>Main</c>, без окна), часть — стражи по исходникам,
/// потому что закрытие вкладок идёт через WPF-представление.
/// </para>
/// </summary>
public class ProjectCloseTabUnloadTests
{
    private string tempDir;
    private string savedLastProject;
    private string savedSessions;
    private string savedBuffers;
    private string savedDesignerFiles;

    [SetUp]
    public void SetUp()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "ProjectCloseUnload_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        savedLastProject = RPA.Properties.Settings.Default.LastLoadedProjectPath;
        savedSessions = RPA.Properties.Settings.Default.ProjectSessions;
        savedBuffers = RPA.Properties.Settings.Default.ProjectUnsavedBuffers;
        savedDesignerFiles = RPA.Properties.Settings.Default.DesignerFiles;

        CustomWfDesigner studio = CustomWfDesigner.GetInstance();
        studio.UnsavedDocumentBuffers.Clear();
        studio.WorkflowDesigners.Clear();

        RPA.Properties.Settings.Default.ProjectSessions = string.Empty;
        RPA.Properties.Settings.Default.ProjectUnsavedBuffers = string.Empty;
        RPA.Properties.Settings.Default.DesignerFiles = string.Empty;
    }

    [TearDown]
    public void TearDown()
    {
        RPA.Properties.Settings.Default.LastLoadedProjectPath = savedLastProject;
        RPA.Properties.Settings.Default.ProjectSessions = savedSessions;
        RPA.Properties.Settings.Default.ProjectUnsavedBuffers = savedBuffers;
        RPA.Properties.Settings.Default.DesignerFiles = savedDesignerFiles;
        RPA.Properties.Settings.Default.Save();

        if (Directory.Exists(tempDir))
        {
            Directory.Delete(tempDir, true);
        }
    }

    // --- Поведение: закрытие проекта выгружает всё проектное состояние. ---

    [Test]
    public void CloseProjectCore_ClearsTabsBuffersAndProjectState()
    {
        string project = NewProjectFolder("A");
        string codeFile = Path.Combine(project, "Program.cs");
        File.WriteAllText(codeFile, "class Program { }");

        var main = new RPA.Models.Main();
        main.OpenCodeDocuments.Add(CodeDocument.FromText(codeFile, "edited", isDirty: false));
        CustomWfDesigner.GetInstance().UnsavedDocumentBuffers.Set(codeFile, "edited", UnsavedDocumentBufferKind.Code);
        RPA.Properties.Settings.Default.LastLoadedProjectPath = project;
        main.ProjectManager.ProjectFolder = project;
        main.ProjectManager.FSNodes = new System.Collections.ObjectModel.ObservableCollection<RPA.Entities.FSNode>
        {
            new RPA.Entities.FSNode(codeFile, FSNodeType.File)
        };

        bool closed = main.CloseProjectCore(null);

        Assert.Multiple(() =>
        {
            Assert.That(closed, Is.True);
            Assert.That(main.OpenCodeDocuments, Is.Empty, "вкладки редактора кода/XAML закрываются");
            Assert.That(CustomWfDesigner.GetInstance().WorkflowDesigners, Is.Empty, "вкладки дизайнеров закрываются");
            Assert.That(CustomWfDesigner.GetInstance().UnsavedDocumentBuffers.Count, Is.Zero,
                "несохранённые буферы уезжают вместе с проектом");
            Assert.That(main.ProjectManager.ProjectFolder, Is.Null, "папка проекта выгружается");
            Assert.That(main.ProjectManager.FSNodes, Is.Empty, "дерево проекта выгружается");
            Assert.That(RPA.Properties.Settings.Default.LastLoadedProjectPath, Is.Empty,
                "последний открытый проект после закрытия неизвестен");
        });
    }

    [Test]
    public void CloseProjectCore_DoesNotStashEditedTabs()
    {
        string project = NewProjectFolder("A");
        string codeFile = Path.Combine(project, "Program.cs");
        File.WriteAllText(codeFile, "class Program { }");

        var main = new RPA.Models.Main();
        main.OpenCodeDocuments.Add(CodeDocument.FromText(codeFile, "edited in editor", isDirty: true));
        RPA.Properties.Settings.Default.LastLoadedProjectPath = project;

        // «Не сохранять»: правки отбрасываются, а не превращаются в буфер закрытого документа.
        _ = main.CloseProjectCore(null);

        Assert.Multiple(() =>
        {
            Assert.That(main.OpenCodeDocuments, Is.Empty);
            Assert.That(CustomWfDesigner.GetInstance().UnsavedDocumentBuffers.Count, Is.Zero,
                "при закрытии проекта буфер не стэшится: иначе правки «воскресают» в следующем проекте");
            Assert.That(File.ReadAllText(codeFile), Is.EqualTo("class Program { }"),
                "выбор «Не сохранять» не пишет файл на диск");
        });
    }

    [Test]
    public void CloseProjectCore_ThenRestoreOfNewProject_StartsWithNoTabs()
    {
        string projectA = NewProjectFolder("A");
        string codeA = Path.Combine(projectA, "Program.cs");
        string xamlA = Path.Combine(projectA, "Activity1.xaml");
        File.WriteAllText(codeA, "class Program { }");
        File.WriteAllText(xamlA, "<Activity />");

        string projectB = NewProjectFolder("B");
        File.WriteAllText(Path.Combine(projectB, "Program.cs"), "class Program { }");

        var main = new RPA.Models.Main();
        main.OpenCodeDocuments.Add(CodeDocument.FromText(codeA, "class Program { }", isDirty: false));
        RPA.Properties.Settings.Default.LastLoadedProjectPath = projectA;

        // Закрытие проекта A сохраняет его сессию (в ней вкладка Program.cs).
        _ = main.CloseProjectCore(null);

        // Открывается проект B: вкладок предыдущего проекта в нём быть не должно.
        main.RestoreSessionState(projectB);

        Assert.Multiple(() =>
        {
            Assert.That(main.OpenCodeDocuments, Is.Empty,
                "сессия проекта A не возвращает свои вкладки в проект B");
        });
    }

    [Test]
    public void RestoreSessionState_SessionOfAnotherProject_DoesNotOpenTabs()
    {
        string projectA = NewProjectFolder("A");
        string codeA = Path.Combine(projectA, "Program.cs");
        File.WriteAllText(codeA, "class Program { }");

        string projectB = NewProjectFolder("B");

        // Одиночная настройка DesignerFiles хранит сессию последнего проекта (здесь — A).
        RPA.Properties.Settings.Default.DesignerFiles = WorkflowSessionState
            .Create(projectA, null, new[] { codeA }, codeA)
            .Serialize();
        RPA.Properties.Settings.Default.ProjectSessions = string.Empty;

        var main = new RPA.Models.Main();
        main.RestoreSessionState(projectB);

        Assert.That(main.OpenCodeDocuments, Is.Empty,
            "fallback на DesignerFiles допустим только для сессии того же проекта");
    }

    // --- Стражи по исходникам: порядок шагов и явное закрытие вкладок. ---

    [Test]
    public void CloseProjectCore_ClosesTabsExplicitlyBeforeModelCleanup()
    {
        string method = MethodBody(ReadSource(@"AiRpaStudio\Models\Main.cs"), "internal bool CloseProjectCore");

        int saveSession = method.IndexOf("SaveSessionState();", StringComparison.Ordinal);
        int closeTabs = method.IndexOf("CloseAllDocumentTabs()", StringComparison.Ordinal);
        int clearCode = method.IndexOf("OpenCodeDocuments.Clear();", StringComparison.Ordinal);
        int clearDesigners = method.IndexOf("CustomWfDesigner.ClearProject();", StringComparison.Ordinal);

        Assert.Multiple(() =>
        {
            Assert.That(closeTabs, Is.GreaterThanOrEqualTo(0),
                "закрытие проекта обязано явно закрывать все вкладки панели документов");
            Assert.That(saveSession, Is.GreaterThanOrEqualTo(0), "сессия сохраняется до закрытия вкладок");
            Assert.That(closeTabs, Is.GreaterThan(saveSession),
                "порядок обязателен: сначала SaveSessionState (активная вкладка ещё известна), затем закрытие вкладок");
            Assert.That(clearCode, Is.GreaterThan(closeTabs), "модель кода чистится после закрытия вкладок");
            Assert.That(clearDesigners, Is.GreaterThan(closeTabs), "модель дизайнеров чистится после закрытия вкладок");
        });
    }

    [Test]
    public void MainView_CloseAllDocumentTabs_ClosesViaCoordinatorAndDetachesHandlers()
    {
        string source = ReadSource(@"AiRpaStudio\Views\MainView.xaml.cs");
        string method = MethodBody(source, "internal void CloseAllDocumentTabs");

        Assert.Multiple(() =>
        {
            Assert.That(method, Does.Contain("tabsCloseCoordinator?.Reset()"),
                "закрытие проекта не выбирает соседнюю вкладку");
            Assert.That(method, Does.Contain("tabsCloseCoordinator.CloseAll(DetachStudioTabHandlers)"),
                "вкладки панели закрываются штатным путём через координатор");
            Assert.That(method, Does.Contain("dockManager?.Layout?.Descendents()"),
                "откреплённые вкладки тоже закрываются: обход идёт по всей раскладке");
            Assert.That(method, Does.Contain("docGroupHelper?.ClearProjectState()"),
                "состояние вкладок проекта (баннеры ошибок) выгружается вместе с проектом");
            Assert.That(method, Does.Contain("RemoveChild(document)"),
                "незакрывшаяся вкладка снимается из панели принудительно, а не остаётся на экране");
        });

        string detach = MethodBody(source, "private void DetachStudioTabHandlers");

        Assert.Multiple(() =>
        {
            Assert.That(detach, Does.Contain("DetachCodeTabHandlers(document)"),
                "вкладка редактора кода отписывается от студии: Closed не должен уходить в модель");
            Assert.That(detach, Does.Contain("DetachDesignerTabHandlers(document)"),
                "вкладка дизайнера отписывается от студии по той же причине");
        });
    }

    [Test]
    public void DocGroupHelper_DoesNotClearPaneInBulk()
    {
        string method = MethodBody(ReadSource(@"AiRpaStudio\Helpers\DocGroupHelper.cs"), "WorkflowDesigners_CollectionChanged");

        Assert.That(method, Does.Not.Contain("docGroup.Children.Clear()"),
            "bulk-очистка панели выбрасывала вкладки, не подняв Closed и не сняв контент из логического дерева менеджера");
        Assert.That(method, Does.Contain("syncWFControlsDelegate(null)"),
            "сброс модели по-прежнему гасит панель свойств");
    }

    [Test]
    public void Main_TabCloseHandlers_DoNotStashBuffersWhileClosingProject()
    {
        string source = ReadSource(@"AiRpaStudio\Models\Main.cs");

        Assert.Multiple(() =>
        {
            Assert.That(MethodBody(source, "public void CmdRemoveDesigner"),
                Does.Contain("stashUnsaved: !_isClosingProject"),
                "во время закрытия проекта дизайнер не кладёт буфер в общую коллекцию");
            Assert.That(MethodBody(source, "public void CmdCloseCodeDocument"),
                Does.Contain("document.IsDirty && !_isClosingProject"),
                "во время закрытия проекта редактор кода не кладёт буфер в общую коллекцию");
        });
    }

    [Test]
    public void Main_RestoreSessionState_GuardsLegacyFallbackByProject()
    {
        string method = MethodBody(ReadSource(@"AiRpaStudio\Models\Main.cs"), "internal void RestoreSessionState");

        Assert.That(method, Does.Contain("WorkflowSessionState.BelongsToProject(legacy, projectPath)"),
            "fallback на одиночную настройку DesignerFiles допустим только для сессии того же проекта");
    }

    /// <summary>Тело метода по имени (грубая, но устойчивая к форматированию выборка).</summary>
    private static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"не найден метод {signature}");

        int open = source.IndexOf('{', start);
        Assert.That(open, Is.GreaterThanOrEqualTo(0), $"не найдено тело метода {signature}");

        int depth = 0;
        for (int i = open; i < source.Length; i++)
        {
            if (source[i] == '{')
            {
                depth++;
            }
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source.Substring(open, i - open + 1);
                }
            }
        }

        Assert.Fail($"не закрыта скобка тела метода {signature}");
        return string.Empty;
    }

    private string NewProjectFolder(string name)
    {
        string folder = Path.Combine(tempDir, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string ReadSource(string relativePath)
    {
        string path = Path.Combine(FindRepositoryRoot(), relativePath);
        Assert.That(File.Exists(path), Is.True, "не найден файл " + relativePath);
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
