using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using AvalonDock.Layout;
using NUnit.Framework;
using RPA.Core;

namespace AiRpaStudio.Tests;

/// <summary>
/// Массовое закрытие вкладок панели документов (<see cref="DocumentTabsCloseCoordinator.CloseAll"/>) —
/// шаг закрытия проекта (<c>Main.CloseProjectCore</c> → <c>MainView.CloseAllDocumentTabs</c>).
/// <para>
/// Баг «при открытии/создании проекта вкладки редактора остаются»: закрытие вкладок было побочным
/// эффектом реакции моделей на очистку коллекций, поэтому вкладки закрывались не все (панель NuGet,
/// безымянные вкладки, откреплённые окна) и не штатным путём. Здесь проверяется настоящая панель
/// AvalonDock (без окна): вкладки обоих видов — дизайнер (путь в <c>Tag</c>), редактор кода/XAML
/// (<c>ContentId</c> = <c>code:…</c>), панель NuGet (<c>ContentId</c> = <c>NuGet</c>) и безымянная.
/// </para>
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class DocumentTabsCloseAllTests
{
    private const string WorkflowA = @"C:\project\A.xaml";
    private const string CodeB = @"C:\project\B.cs";
    private const string NuGetContentId = "NuGet";

    [Test]
    public void CloseAll_ClosesDesignerCodeNuGetAndAnonymousTabs()
    {
        LayoutDocumentPane pane = new LayoutDocumentPane();
        DocumentTabsCloseCoordinator coordinator = new DocumentTabsCloseCoordinator(pane);

        LayoutDocument designer = AddDesignerTab(pane, WorkflowA);
        LayoutDocument code = AddCodeTab(pane, CodeB);
        LayoutDocument nuGet = AddTab(pane, new LayoutDocument { Title = "NuGet", ContentId = NuGetContentId, Content = new Border() });
        LayoutDocument anonymous = AddTab(pane, new LayoutDocument { Title = "Новый процесс", Content = new Border() });

        List<LayoutDocument> closed = new List<LayoutDocument>();
        foreach (LayoutDocument tab in new[] { designer, code, nuGet, anonymous })
        {
            tab.Closed += (sender, args) => closed.Add((LayoutDocument)sender);
        }

        IReadOnlyList<LayoutDocument> remaining = coordinator.CloseAll();

        Assert.Multiple(() =>
        {
            Assert.That(remaining, Is.Empty, "закрыться обязаны все вкладки — иначе в новом проекте останутся чужие");
            Assert.That(pane.Children.OfType<LayoutDocument>(), Is.Empty, "панель документов после закрытия проекта пуста");
            Assert.That(closed, Is.EquivalentTo(new[] { designer, code, nuGet, anonymous }),
                "каждая вкладка закрывается штатным путём (Closed поднимается), а не выбрасывается из панели");
        });
    }

    [Test]
    public void CloseAll_DetachesStudioHandlersBeforeClosingEveryTab()
    {
        LayoutDocumentPane pane = new LayoutDocumentPane();
        DocumentTabsCloseCoordinator coordinator = new DocumentTabsCloseCoordinator(pane);

        LayoutDocument designer = AddDesignerTab(pane, WorkflowA);
        LayoutDocument code = AddCodeTab(pane, CodeB);

        List<LayoutDocument> detached = new List<LayoutDocument>();
        List<bool> stillInPaneAtDetach = new List<bool>();

        coordinator.CloseAll(document =>
        {
            detached.Add(document);
            stillInPaneAtDetach.Add(pane.Children.Contains(document));
        });

        Assert.Multiple(() =>
        {
            Assert.That(detached, Is.EquivalentTo(new[] { designer, code }),
                "студийные обработчики снимаются у каждой вкладки: иначе закрытие уходит в модель и стэшит буферы");
            Assert.That(stillInPaneAtDetach, Is.All.True,
                "обработчики снимаются ДО закрытия вкладки — пока она ещё в панели");
        });
    }

    [Test]
    public void CloseAll_DoesNotSelectNeighbourTab()
    {
        LayoutDocumentPane pane = new LayoutDocumentPane();
        DocumentTabsCloseCoordinator coordinator = new DocumentTabsCloseCoordinator(pane);

        LayoutDocument a = AddDesignerTab(pane, WorkflowA);
        LayoutDocument b = AddCodeTab(pane, CodeB);
        Select(a);

        coordinator.CloseAll();

        Assert.Multiple(() =>
        {
            Assert.That(coordinator.PendingActivation, Is.Null,
                "при закрытии проекта соседнюю вкладку выбирать не нужно: панель остаётся пустой");
            Assert.That(coordinator.ApplyPendingActivation(), Is.Null);
            Assert.That(b.IsSelected, Is.False, "ни одна вкладка не становится активной");
        });
    }

    [Test]
    public void CloseAll_EmptyPane_IsNoOp()
    {
        LayoutDocumentPane pane = new LayoutDocumentPane();
        DocumentTabsCloseCoordinator coordinator = new DocumentTabsCloseCoordinator(pane);

        Assert.Multiple(() =>
        {
            Assert.That(coordinator.CloseAll(), Is.Empty);
            Assert.That(coordinator.CloseAll(null), Is.Empty, "повторный вызов на пустой панели безопасен");
        });
    }

    [Test]
    public void CloseAll_TabThatRefusesToClose_IsReportedAsRemaining()
    {
        LayoutDocumentPane pane = new LayoutDocumentPane();
        DocumentTabsCloseCoordinator coordinator = new DocumentTabsCloseCoordinator(pane);

        LayoutDocument sticky = AddDesignerTab(pane, WorkflowA);
        sticky.Closing += (sender, args) => args.Cancel = true;

        IReadOnlyList<LayoutDocument> remaining = coordinator.CloseAll();

        Assert.Multiple(() =>
        {
            Assert.That(remaining, Is.EqualTo(new[] { sticky }),
                "незакрытая вкладка возвращается вызывающему: он снимает её из панели и пишет предупреждение");
            Assert.That(pane.Children.OfType<LayoutDocument>(), Is.EqualTo(new[] { sticky }));
        });
    }

    private static LayoutDocument AddDesignerTab(LayoutDocumentPane pane, string filePath)
    {
        return AddTab(pane, new LayoutDocument
        {
            Title = System.IO.Path.GetFileName(filePath),
            Content = new Border { Tag = filePath }
        });
    }

    private static LayoutDocument AddCodeTab(LayoutDocumentPane pane, string filePath)
    {
        return AddTab(pane, new LayoutDocument
        {
            Title = System.IO.Path.GetFileName(filePath),
            Content = new Border(),
            ContentId = DocumentTabsCloseCoordinator.CodeContentIdPrefix + filePath
        });
    }

    private static LayoutDocument AddTab(LayoutDocumentPane pane, LayoutDocument tab)
    {
        pane.Children.Add(tab);
        return tab;
    }

    private static void Select(LayoutDocument tab)
    {
        tab.IsActive = true;
        tab.IsSelected = true;
    }
}
