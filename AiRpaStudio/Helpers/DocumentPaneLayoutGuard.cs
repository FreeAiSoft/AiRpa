using System.Collections.Generic;
using System.Linq;
using AvalonDock.Layout;
using RPA.Logging;

namespace RPA.Helpers
{
    /// <summary>
    /// Инвариант «в раскладке главного окна есть панель документов» (план
    /// <c>Designer_EmptyState_Fix_Plan.md</c>, Ф1-Ф3).
    /// <para>
    /// Заглушка пустого дизайнера (клеточка + плита-подсказка) объявлена в
    /// <c>ControlTemplate</c> панели документов (<c>AvalonDock.Themes.Metro\Theme.xaml</c>), а сам
    /// <c>LayoutDocumentPaneControl</c> создаётся <c>DockingManager</c> только для панели, реально
    /// лежащей в модели раскладки. Нет панели в главном окне — нет ни заглушки, ни места под вкладки:
    /// видна просто пустая область цвета полотна (<c>AvalonDock_Backdrop</c>).
    /// </para>
    /// </summary>
    internal static class DocumentPaneLayoutGuard
    {
        /// <summary>Все панели документов раскладки, включая панели плавающих окон.</summary>
        internal static List<LayoutDocumentPane> FindAllDocumentPanes(LayoutRoot layoutRoot)
        {
            if (layoutRoot == null)
            {
                return new List<LayoutDocumentPane>();
            }

            return layoutRoot.Descendents().OfType<LayoutDocumentPane>().ToList();
        }

        /// <summary>Панели документов главного окна (не внутри плавающего окна).</summary>
        internal static List<LayoutDocumentPane> FindMainWindowDocumentPanes(LayoutRoot layoutRoot)
        {
            return FindAllDocumentPanes(layoutRoot).Where(IsInMainWindow).ToList();
        }

        /// <summary>
        /// Лежит ли элемент в раскладке главного окна: панель документов плавающего окна не может быть
        /// панелью студии — её заглушка рисуется в отцепленном окне, а вкладки уезжают туда же.
        /// </summary>
        internal static bool IsInMainWindow(ILayoutElement element)
        {
            return element != null && element.FindParent<LayoutDocumentFloatingWindow>() == null;
        }

        /// <summary>Чем закончилась проверка инварианта и что было в раскладке до правки.</summary>
        internal sealed class DocumentPaneCheckResult
        {
            /// <summary>Панель документов главного окна — то, что студия держит в <c>docGroup</c>.</summary>
            internal LayoutDocumentPane Pane { get; set; }

            /// <summary>Панель пришлось вставить в главное окно: состояние раскладки было сломано.</summary>
            internal bool Repaired { get; set; }

            /// <summary>Вставлена новая панель, а не готовая панель студии (<c>preferredPane</c>).</summary>
            internal bool CreatedPane { get; set; }

            /// <summary>Сколько всего панелей документов было в раскладке до правки.</summary>
            internal int PanesBefore { get; set; }

            /// <summary>Среди панелей раскладки были панели плавающих окон.</summary>
            internal bool HadFloatingPane { get; set; }
        }

        /// <summary>
        /// Проверяет инвариант «в главном окне есть панель документов» и, если он нарушен, вставляет
        /// панель в центральную группу документов главного окна (та же схема, что в
        /// <c>MainView.CreateDefaultLayout</c>).
        /// <para>
        /// Панель из плавающего окна насильно не переносится: отцепленное окно — часть
        /// пользовательской раскладки, поэтому для главного окна создаётся новая панель.
        /// </para>
        /// </summary>
        internal static DocumentPaneCheckResult EnsureMainWindowDocumentPane(LayoutRoot layoutRoot, LayoutDocumentPane preferredPane)
        {
            var result = new DocumentPaneCheckResult { Pane = preferredPane };

            if (layoutRoot == null)
            {
                return result;
            }

            List<LayoutDocumentPane> panes = FindAllDocumentPanes(layoutRoot);
            result.PanesBefore = panes.Count;
            result.HadFloatingPane = panes.Any(pane => !IsInMainWindow(pane));

            LayoutDocumentPane mainWindowPane = panes.FirstOrDefault(pane => IsInMainWindow(pane));
            if (mainWindowPane != null)
            {
                result.Pane = mainWindowPane;
                return result;
            }

            // Готовая панель студии вставляется, только если она ещё нигде не лежит.
            LayoutDocumentPane paneToInsert = preferredPane != null && preferredPane.Parent == null
                ? preferredPane
                : new LayoutDocumentPane();

            result.CreatedPane = !ReferenceEquals(paneToInsert, preferredPane);
            result.Repaired = InsertIntoMainWindow(layoutRoot, paneToInsert);
            result.Pane = result.Repaired ? paneToInsert : preferredPane;

            return result;
        }

        /// <summary>
        /// Убирает из панели вкладки без содержимого (вариант А этапа 4 плана): такая вкладка ничего
        /// не показывает, но <c>Model.ChildrenCount</c> из-за неё больше нуля — заглушка пустого
        /// дизайнера пропадает, а вместо неё остаётся пустая плита.
        /// </summary>
        /// <param name="pane">Панель документов.</param>
        /// <param name="context">Кто чистит — попадает в журнал.</param>
        /// <returns>Сколько вкладок убрано.</returns>
        internal static int DropContentlessDocuments(LayoutDocumentPane pane, string context = null)
        {
            if (pane == null)
            {
                return 0;
            }

            List<LayoutDocument> contentless = pane.Children
                .OfType<LayoutDocument>()
                .Where(document => document.Content == null)
                .ToList();

            if (contentless.Count == 0)
            {
                return 0;
            }

            foreach (LayoutDocument document in contentless)
            {
                string title = string.IsNullOrWhiteSpace(document.Title) ? "без названия" : document.Title;
                Log.Write($"EmptyState: вкладка без содержимого убрана из панели документов ({title}" +
                          $"{(string.IsNullOrWhiteSpace(context) ? string.Empty : ", " + context)})");

                // именно Remove, а не Close: у такой вкладки нет содержимого, а Closed ушёл бы в
                // модель требованием закрыть документ, которого нет.
                pane.Children.Remove(document);
            }

            return contentless.Count;
        }

        /// <summary>Вставляет панель в центральную группу документов главного окна.</summary>
        private static bool InsertIntoMainWindow(LayoutRoot layoutRoot, LayoutDocumentPane pane)
        {
            if (layoutRoot == null || pane == null || pane.Parent != null)
            {
                return false;
            }

            LayoutPanel rootPanel = layoutRoot.RootPanel;
            if (rootPanel == null)
            {
                rootPanel = new LayoutPanel();
                layoutRoot.RootPanel = rootPanel;
            }

            LayoutDocumentPaneGroup group = rootPanel
                .Descendents()
                .OfType<LayoutDocumentPaneGroup>()
                .FirstOrDefault(candidate => IsInMainWindow(candidate));

            if (group == null)
            {
                group = new LayoutDocumentPaneGroup();
                rootPanel.Children.Add(group);
            }

            group.Children.Add(pane);

            return ReferenceEquals(pane.Parent, group);
        }
    }
}
