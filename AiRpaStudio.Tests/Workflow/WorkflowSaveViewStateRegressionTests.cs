using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using AiRpaStudio.Tests.Design;
using NUnit.Framework;
using RPA.Core.Workflow;
using RPA.Logging;

namespace AiRpaStudio.Tests.Workflow
{
    /// <summary>
    /// Регрессия: при сохранении loose-XAML в студии (открытие → Flush → WorkflowDesigner.Save)
    /// у Sequence появлялся прямой <c>sap:WorkflowViewStateService.ViewState</c>, хотя то же состояние
    /// уже лежало в каноническом <c>sap2010:ViewStateManager</c>. Из-за этого конструктор выдавал
    /// предупреждение «'ViewState' property has already been set on 'Sequence'».
    /// <para>
    /// Причина была в <c>LooseXamlRoundTripSerializer.SerializeObject</c>: он писал сырым
    /// <c>ActivityBuilderXamlWriter</c> (attached-properties как есть) вместо штатного
    /// <c>WorkflowDesignerXamlHelper.SerializeToString</c>, который переносит ViewState в
    /// <c>ViewStateManager</c> (<c>ViewStateXamlHelper.ConvertAttachedPropertiesToViewState</c>).
    /// Фикс — <c>RemoveDirectViewState</c>: удаляет прямой ViewState только тогда, когда тот же ViewState
    /// уже есть в ViewStateManager (иначе теряется состояние раскрытия/свёрнутости у файлов без
    /// ViewStateManager).
    /// </para>
    /// </summary>
    [TestFixture]
    public class WorkflowSaveViewStateRegressionTests
    {
        private const string DesignerNamespace = "http://schemas.microsoft.com/netfx/2009/xaml/activities/presentation";
        private const string Designer2010Namespace = "http://schemas.microsoft.com/netfx/2010/xaml/activities/presentation";
        private const string ViewStateMemberName = "WorkflowViewStateService.ViewState";

        [Test]
        public void Rpa1_DesignerFlush_DoesNotEmitDirectViewState()
        {
            string rpa1 = FindRpa1();
            string[] xamlFiles = Directory.GetFiles(rpa1, "*.xaml", SearchOption.TopDirectoryOnly);

            LooseFlushReport report = DesignerBenchProxy.Shared.LooseFlush(
                Path.Combine(rpa1, "Main.xaml"),
                xamlFiles);

            Assert.That(report.Error, Is.Null.Or.Empty, report.Description);
            Assert.That(report.FlushedText, Is.Not.Null.And.Not.Empty, report.Description);

            XDocument document = XDocument.Parse(report.FlushedText);

            bool managerHasViewState = document.Root.DescendantsAndSelf()
                .Any(e => e.Name.LocalName == "ViewStateData"
                    && e.Name.NamespaceName == Designer2010Namespace
                    && (string)e.Attribute("Id") == "Sequence_1"
                    && e.Elements().Any(c => c.Name.NamespaceName == DesignerNamespace && c.Name.LocalName == ViewStateMemberName));

            bool sequenceHasDirectViewState = document.Root.DescendantsAndSelf()
                .Any(e => e.Name.LocalName == "Sequence"
                    && e.Elements().Any(c => c.Name.NamespaceName == DesignerNamespace && c.Name.LocalName == ViewStateMemberName));

            Assert.That(managerHasViewState, Is.True,
                "ViewStateManager обязан хранить ViewState для Sequence_1");
            Assert.That(sequenceHasDirectViewState, Is.False,
                "Flush не должен оставлять прямой ViewState на Sequence, если он уже есть в ViewStateManager");
        }

        [Test]
        public void Rpa1_MainRoundTrip_DoesNotEmitDirectViewState()
        {
            string rpa1 = FindRpa1();
            string[] xamlFiles = Directory.GetFiles(rpa1, "*.xaml", SearchOption.TopDirectoryOnly);

            WorkflowTypeRegistry registry = WorkflowTypeRegistry.Scan(xamlFiles);
            var service = new LooseXamlDocumentPersistenceService(registry);
            var builder = (System.Activities.ActivityBuilder)service.Load(Path.Combine(rpa1, "Main.xaml"));

            string flushed = null;
            var flushingService = new LooseXamlDocumentPersistenceService(registry, text => flushed = text);
            flushingService.Flush(builder);

            Assert.That(flushed, Is.Not.Null.And.Not.Empty, "Flush обязан вернуть XAML");

            XDocument document = XDocument.Parse(flushed);

            bool managerHasViewState = document.Root.DescendantsAndSelf()
                .Any(e => e.Name.LocalName == "ViewStateData"
                    && e.Name.NamespaceName == Designer2010Namespace
                    && (string)e.Attribute("Id") == "Sequence_1"
                    && e.Elements().Any(c => c.Name.NamespaceName == DesignerNamespace && c.Name.LocalName == ViewStateMemberName));

            bool sequenceHasDirectViewState = document.Root.DescendantsAndSelf()
                .Any(e => e.Name.LocalName == "Sequence"
                    && e.Elements().Any(c => c.Name.NamespaceName == DesignerNamespace && c.Name.LocalName == ViewStateMemberName));

            Assert.That(managerHasViewState, Is.True,
                "канонический ViewState в ViewStateManager обязан сохраниться");
            Assert.That(sequenceHasDirectViewState, Is.False,
                "сырой round-trip не должен дублировать ViewState на Sequence");
        }

        [Test]
        public void Rpa1_SubProcess3RoundTrip_KeepsInlineViewStateWhenNoManager()
        {
            string rpa1 = FindRpa1();
            string[] xamlFiles = Directory.GetFiles(rpa1, "*.xaml", SearchOption.TopDirectoryOnly);

            WorkflowTypeRegistry registry = WorkflowTypeRegistry.Scan(xamlFiles);
            var service = new LooseXamlDocumentPersistenceService(registry);
            var builder = (System.Activities.ActivityBuilder)service.Load(Path.Combine(rpa1, "SubProcess3.xaml"));

            string flushed = null;
            var flushingService = new LooseXamlDocumentPersistenceService(registry, text => flushed = text);
            flushingService.Flush(builder);

            Assert.That(flushed, Is.Not.Null.And.Not.Empty, "Flush обязан вернуть XAML");

            XDocument document = XDocument.Parse(flushed);
            bool sequenceHasInlineViewState = document.Root.DescendantsAndSelf()
                .Any(e => e.Name.LocalName == "Sequence"
                    && e.Elements().Any(c => c.Name.NamespaceName == DesignerNamespace && c.Name.LocalName == ViewStateMemberName));

            Assert.That(sequenceHasInlineViewState, Is.True,
                "файл без ViewStateManager обязан сохранить инлайновый ViewState — иначе теряется состояние раскрытия");
        }

        [Test]
        public void Rpa1_MainRoundTrip_LogsDetectedAndRemovedDuplicate()
        {
            string rpa1 = FindRpa1();
            string[] xamlFiles = Directory.GetFiles(rpa1, "*.xaml", SearchOption.TopDirectoryOnly);

            string originalPath = SourceLocationMappingDiagnostics.LogPath;
            string tempLog = Path.Combine(Path.GetTempPath(), "airpa-viewstate-" + Guid.NewGuid().ToString("N") + ".log");
            SourceLocationMappingDiagnostics.LogPath = tempLog;

            try
            {
                SourceLocationMappingDiagnostics.Reset();

                WorkflowTypeRegistry registry = WorkflowTypeRegistry.Scan(xamlFiles);
                var service = new LooseXamlDocumentPersistenceService(registry);
                var builder = (System.Activities.ActivityBuilder)service.Load(Path.Combine(rpa1, "Main.xaml"));

                var flushingService = new LooseXamlDocumentPersistenceService(registry, text => { });
                flushingService.Flush(builder);

                Assert.That(File.Exists(tempLog), Is.True, "диагностика обязана записать файл лога");

                string log = File.ReadAllText(tempLog);
                Assert.That(log, Does.Contain("LooseXamlDocumentPersistenceService.Flush:"),
                    "лог обязан фиксировать путь сохранения loose-XAML");
                Assert.That(log, Does.Contain("DUPLICATE ViewState"),
                    "сырой этап обязан зафиксировать найденный дубль: " + log);
                Assert.That(log, Does.Contain("NO_DIRECT_VIEWSTATE"),
                    "после RemoveDirectViewState финальный XAML не должен содержать прямого ViewState: " + log);
            }
            finally
            {
                SourceLocationMappingDiagnostics.LogPath = originalPath;
                TryDeleteFile(tempLog);
            }
        }

        private static string FindRpa1()
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);

            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AiRpa.sln")))
            {
                directory = directory.Parent;
            }

            if (directory == null)
            {
                throw new InvalidOperationException("AiRpa.sln не найден — RPA-1 негде искать.");
            }

            string rpa1 = Path.Combine(directory.FullName, "RPA-1");
            Assert.That(Directory.Exists(rpa1), Is.True, "нет эталонного проекта RPA-1: " + rpa1);
            return rpa1;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
                // временный файл может быть занят — не критично для теста
            }
        }
    }
}
