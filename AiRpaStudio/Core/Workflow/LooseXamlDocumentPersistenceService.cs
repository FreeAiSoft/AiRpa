using System;
using System.Activities.Debugger;
using System.Activities.Presentation.Hosting;
using System.Activities.XamlIntegration;
using System.IO;
using System.Xaml;
using System.Xml;
using RPA.Logging;
using RPA.Helpers;
using RPA.Core;

namespace RPA.Core.Workflow
{
    /// <summary>
    /// Реализация <see cref="IDocumentPersistenceService"/> для loose-XAML: загружает
    /// <c>Main.xaml</c> без сборки проекта, резолвя вложенные ссылки <c>&lt;local:SubProcessN/&gt;</c>
    /// в <see cref="System.Activities.DynamicActivity"/> через <see cref="LooseActivityXamlSchemaContext"/>.
    /// <para>
    /// Обратная сериализация (<c>Flush</c>) возвращает фасады обратно в <c>&lt;local:SubProcessN/&gt;</c>
    /// и отдаёт готовый XAML через <see cref="_setText"/>, чтобы штатный <c>WorkflowDesigner.Save</c>
    /// записал в файл ровно этот текст.
    /// </para>
    /// </summary>
    internal sealed class LooseXamlDocumentPersistenceService : IDocumentPersistenceService
    {
        private readonly WorkflowTypeRegistry _registry;
        private readonly Action<string> _setText;
        private readonly string _initialText;
        private string _loadedFile;

        internal LooseXamlDocumentPersistenceService(WorkflowTypeRegistry registry, Action<string> setText = null, string initialText = null)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _setText = setText;
            _initialText = initialText;
        }

        public object Load(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                throw new ArgumentException("Путь к XAML-файлу не задан.", nameof(fileName));
            }

            _loadedFile = fileName;

            // Внешние NuGet-активности (clr-namespace:...;assembly=...) должны быть загружены
            // в AppDomain до десериализации XAML — иначе LooseActivityXamlSchemaContext резолвит
            // их штатным CLR-резолвером и дизайнер падает с XamlObjectWriterException.
            LooseXamlProjectService.EnsureDependenciesForXaml(fileName);

            string xaml = _initialText ?? File.ReadAllText(fileName);
            SourceLocationMappingDiagnostics.Write($"LooseXamlDocumentPersistenceService.Load: file={fileName} length={xaml.Length}");

            var schemaContext = new LooseActivityXamlSchemaContext(_registry);
            SourceLocationMappingDiagnostics.Write($"LooseXamlDocumentPersistenceService.Load: schemaContext={schemaContext.GetType().FullName}");

            // XamlDebuggerXmlReader обязателен: обычная загрузка (XamlXmlReader) оставляет отладочные
            // символы <sads:DebugSymbol.Symbol> сырой строкой, и SourceLocationProvider.CollectMapping
            // не строит карту SourceLocation. Без неё DebuggerService.CurrentLocation всегда null, а вставка
            // точки останова падает с ArgumentNullException (пустой SourceLocation как ключ словаря).
            try
            {
            using (var textReader = new StringReader(xaml))
            using (var debuggerReader = new XamlDebuggerXmlReader(textReader, schemaContext))
            using (var builderReader = ActivityXamlServices.CreateBuilderReader(debuggerReader, schemaContext))
            {
                object loaded = XamlServices.Load(builderReader);
                SourceLocationMappingDiagnostics.Write($"LooseXamlDocumentPersistenceService.Load: loaded={(loaded == null ? "<null>" : loaded.GetType().FullName)}");
                return loaded;
            }
            }
            catch (Exception ex)
            {
                DesignerErrorReporter.Report(DesignerErrorCapture.Capture(fileName, ex, xaml));
                throw;
            }
        }

        public void Flush(object documentRoot)
        {
            if (documentRoot == null)
            {
                throw new ArgumentNullException(nameof(documentRoot));
            }

            SourceLocationMappingDiagnostics.Write(
                "LooseXamlDocumentPersistenceService.Flush: file=" + (_loadedFile ?? "<null>")
                + " documentRoot=" + documentRoot.GetType().FullName);

            string xaml = LooseXamlRoundTripSerializer.Serialize(documentRoot, _registry);
            SourceLocationMappingDiagnostics.Write(
                "LooseXamlDocumentPersistenceService.Flush: serialized length=" + xaml.Length);

            if (!string.IsNullOrWhiteSpace(_loadedFile))
            {
                xaml = DebugSymbolInjector.Inject(xaml, _loadedFile, new LooseActivityXamlSchemaContext(_registry));
            }

            _setText?.Invoke(xaml);
        }

        public void OnModelChanged(object documentRoot)
        {
            // Текст документа обновляет сам WorkflowDesigner; наша модель не хранит состояние.
        }
    }
}
