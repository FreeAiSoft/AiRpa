using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RPA.NuGet.Models;
using RPA.NuGet.Services;
using RPA.NuGet.ViewModels;

namespace AiRpaStudio.Tests;

/// <summary>
/// Источники NuGet: чтение внешних конфигов (машина/решение), импорт в per-project хранилище и
/// явные действия с NuGet.Config (создание/экспорт). Все тесты без сети и без записи в реальные
/// конфиги пользователя — работают во временных каталогах.
/// </summary>
[TestFixture]
public class NuGetSourcesConfigTests
{
    [Test]
    public void LoadSolutionSources_ReadsConfigWithoutWriting()
    {
        string directory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "NuGet.Config"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources><clear />"
                + "<add key=\"corp\" value=\"https://corp.example.org/v3/index.json\" />"
                + "</packageSources></configuration>");

            var service = new NuGetSourcesService();
            IReadOnlyList<NuGetSourceDefinition> sources = service.LoadSolutionSources(directory);

            Assert.Multiple(() =>
            {
                Assert.That(sources.Select(source => source.Name), Does.Contain("corp"),
                    "источник уровня решения читается из NuGet.Config");
                Assert.That(sources.Single(source => source.Name == "corp").Origin, Is.EqualTo(NuGetSourceOrigin.Solution));
                Assert.That(sources.Single(source => source.Name == "corp").IsReadOnly, Is.True);
                Assert.That(Directory.GetFiles(directory).Length, Is.EqualTo(1),
                    "чтение решения не должно создавать файлы в каталоге проекта");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void WriteConfig_WritesEnabledAndDisabledSources()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "NuGet.Config");
            var service = new NuGetSourcesService();
            service.WriteConfig(path, new[]
            {
                new NuGetSourceDefinition { Name = "corp", Url = "https://corp.example.org/v3/index.json", IsEnabled = true },
                new NuGetSourceDefinition { Name = "off", Url = "https://off.example.org/v3/index.json", IsEnabled = false },
            });

            string config = File.ReadAllText(path);
            Assert.Multiple(() =>
            {
                Assert.That(config, Does.Contain("corp"));
                Assert.That(config, Does.Contain("off"));
                Assert.That(config, Does.Contain("disabledPackageSources"));
                Assert.That(config, Does.Contain("value=\"true\""), "выключенный источник попадает в disabledPackageSources");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void OpenSources_LoadsExternalSourcesFromSolutionConfig()
    {
        string directory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "NuGet.Config"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources><clear />"
                + "<add key=\"corp\" value=\"https://corp.example.org/v3/index.json\" />"
                + "</packageSources></configuration>");

            var model = new NuGetPanelViewModel();
            LoadProject(model, directory);

            model.OpenSourcesCommand.Execute(null);

            Assert.That(model.ExternalSources.Select(source => source.Name), Does.Contain("corp"),
                "внешние источники решения видны в оверлее");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void ImportSource_AddsExternalSourceToProject()
    {
        string directory = CreateTempDirectory();
        try
        {
            var model = new NuGetPanelViewModel();
            InMemoryStore store = LoadProject(model, directory);

            var external = new NuGetSourceDefinition { Name = "corp", Url = "https://corp.example.org/v3/index.json", IsEnabled = true };
            model.ExternalSources.Add(external);
            model.SelectedExternalSource = external;

            model.ImportSourceCommand.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(model.SourceItems.Select(item => item.Name), Does.Contain("corp"),
                    "внешний источник импортирован в источники проекта");
                Assert.That(store.Items.Select(item => item.Name), Does.Contain("corp"),
                    "импорт персистится через хук SaveProjectSources");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void ExportProjectSources_WritesNuGetConfig()
    {
        string directory = CreateTempDirectory();
        try
        {
            var model = new NuGetPanelViewModel();
            LoadProject(model, directory, new[]
            {
                new NuGetSourceDefinition { Name = "corp", Url = "https://corp.example.org/v3/index.json", IsEnabled = true }
            });

            model.ExportProjectSourcesToConfigCommand.Execute(null);

            string configPath = Path.Combine(directory, "NuGet.Config");
            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(configPath), Is.True, "экспорт создаёт NuGet.Config в каталоге проекта");
                Assert.That(File.ReadAllText(configPath), Does.Contain("corp"),
                    "источник проекта записан в NuGet.Config");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void CreateNuGetConfig_CreatesOnlyOnce()
    {
        string directory = CreateTempDirectory();
        try
        {
            var model = new NuGetPanelViewModel();
            LoadProject(model, directory, new[]
            {
                new NuGetSourceDefinition { Name = "corp", Url = "https://corp.example.org/v3/index.json", IsEnabled = true }
            });

            model.CreateNuGetConfigCommand.Execute(null);
            model.CreateNuGetConfigCommand.Execute(null);

            Assert.That(File.Exists(Path.Combine(directory, "NuGet.Config")), Is.True);
            Assert.That(model.StatusText, Does.Contain("already exists"),
                "повторное создание не перезаписывает существующий файл");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void AddSourceMapping_AddsPatternToExistingMapping()
    {
        string directory = CreateTempDirectory();
        try
        {
            string configPath = Path.Combine(directory, "NuGet.Config");
            File.WriteAllText(configPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration>"
                + "<packageSources><clear /><add key=\"local\" value=\"packages\" /></packageSources>"
                + "<packageSourceMapping><packageSource key=\"local\"><package pattern=\"AgentToolkit\" /></packageSource></packageSourceMapping>"
                + "</configuration>");

            var service = new NuGetSourcesService();
            service.AddSourceMapping(directory, "local", "ExternalTestCalc");

            string config = File.ReadAllText(configPath);
            Assert.Multiple(() =>
            {
                Assert.That(config, Does.Contain("pattern=\"ExternalTestCalc\""),
                    "pattern добавляется в существующую секцию packageSourceMapping");
                Assert.That(config, Does.Contain("pattern=\"AgentToolkit\""),
                    "существующий pattern не удаляется");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void AddSourceMapping_CreatesSectionWhenMissing()
    {
        string directory = CreateTempDirectory();
        try
        {
            string configPath = Path.Combine(directory, "NuGet.Config");
            File.WriteAllText(configPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration>"
                + "<packageSources><add key=\"local\" value=\"packages\" /></packageSources>"
                + "</configuration>");

            var service = new NuGetSourcesService();
            service.AddSourceMapping(directory, "local", "ExternalTestCalc");

            string config = File.ReadAllText(configPath);
            Assert.Multiple(() =>
            {
                Assert.That(config, Does.Contain("packageSourceMapping"));
                Assert.That(config, Does.Contain("key=\"local\""));
                Assert.That(config, Does.Contain("pattern=\"ExternalTestCalc\""));
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }


    // --- служебное ---
    [Test]
    public void LoadSolutionSources_ClearRemovesInheritedSources()
    {
        string root = CreateTempDirectory();
        string project = Path.Combine(root, "proj");
        Directory.CreateDirectory(project);
        try
        {
            File.WriteAllText(Path.Combine(root, "NuGet.Config"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources>"
                + "<add key=\"inherited\" value=\"https://inherited.example.org/v3/index.json\" />"
                + "</packageSources></configuration>");
            File.WriteAllText(Path.Combine(project, "NuGet.Config"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources><clear />"
                + "<add key=\"corp\" value=\"https://corp.example.org/v3/index.json\" />"
                + "</packageSources></configuration>");

            var service = new NuGetSourcesService();
            IReadOnlyList<NuGetSourceDefinition> sources = service.LoadSolutionSources(project);

            Assert.Multiple(() =>
            {
                Assert.That(sources.Select(source => source.Name), Does.Not.Contain("inherited"),
                    "clear в ближайшем конфиге удаляет унаследованные источники");
                Assert.That(sources.Select(source => source.Name), Does.Contain("corp"));
            });
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadSolutionSources_IgnoresCredentialsAndFallbackFolders()
    {
        string directory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "NuGet.Config"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration>"
                + "<packageSources><add key=\"corp_creds\" value=\"https://corp.example.org/v3/index.json\" /></packageSources>"
                + "<packageSourceCredentials><corp_creds><add key=\"Username\" value=\"user\" /></corp_creds></packageSourceCredentials>"
                + "<fallbackPackageFolders><add key=\"fallback\" value=\"C:\\fallback\" /></fallbackPackageFolders>"
                + "</configuration>");

            var service = new NuGetSourcesService();
            IReadOnlyList<NuGetSourceDefinition> sources = service.LoadSolutionSources(directory);

            Assert.Multiple(() =>
            {
                Assert.That(sources.Select(source => source.Name), Does.Contain("corp_creds"));
                Assert.That(sources.Select(source => source.Name), Does.Not.Contain("fallback"),
                    "fallbackPackageFolders не являются источниками пакетов");
                Assert.That(sources.Count(source => source.Name == "corp_creds"), Is.EqualTo(1),
                    "credentials/fallback не должны порождать дубли источников");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void LoadSolutionSources_SetsSourceConfigPathAndOriginLabel()
    {
        string directory = CreateTempDirectory();
        try
        {
            string configPath = Path.Combine(directory, "NuGet.Config");
            File.WriteAllText(configPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources>"
                + "<add key=\"corp_path\" value=\"https://corp.example.org/v3/index.json\" />"
                + "</packageSources></configuration>");

            var service = new NuGetSourcesService();
            IReadOnlyList<NuGetSourceDefinition> sources = service.LoadSolutionSources(directory);

            NuGetSourceDefinition corp = sources.Single(source => source.Name == "corp_path");
            Assert.Multiple(() =>
            {
                Assert.That(corp.SourceConfigPath, Is.EqualTo(configPath),
                    "внешний источник хранит путь к своему NuGet.Config");
                Assert.That(corp.OriginLabel, Is.EqualTo("Solution"));
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }



    [Test]
    public void LoadProject_WithoutProjectSources_FallsBackToConfigSources()
    {
        string directory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "NuGet.Config"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources><clear />"
                + "<add key=\"corp\" value=\"https://corp.example.org/v3/index.json\" />"
                + "</packageSources></configuration>");

            var model = new NuGetPanelViewModel();
            InMemoryStore store = LoadProject(model, directory);

            Assert.Multiple(() =>
            {
                Assert.That(model.Sources.Select(source => source.Name), Does.Contain("corp"),
                    "при пустом per-project хранилище выпадающий список берёт источники из NuGet.Config");
                Assert.That(model.SelectedSource, Is.Not.Null);
                Assert.That(model.SelectedSource.Url, Is.EqualTo("https://corp.example.org/v3/index.json"),
                    "фолбэк-источник выбирается автоматически");
                Assert.That(model.SourceItems, Is.Empty,
                    "фолбэк не попадает в редактируемый per-project список");
                Assert.That(store.Items, Is.Empty,
                    "фолбэк не персистится в per-project хранилище");
                Assert.That(Directory.GetFiles(directory).Length, Is.EqualTo(2),
                    "фолбэк не создаёт файлов: только Demo.csproj и NuGet.Config");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void LoadProject_WithoutAnySources_ShowsEmptyState()
    {
        string directory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "NuGet.Config"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration><packageSources><clear />"
                + "</packageSources></configuration>");

            var model = new NuGetPanelViewModel();
            LoadProject(model, directory);

            Assert.Multiple(() =>
            {
                Assert.That(model.Sources, Is.Empty,
                    "пустой NuGet.Config без источников не даёт строк в выпадающем списке");
                Assert.That(model.SelectedSource, Is.Null);
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void ImportAll_AddsExternalSourcesToProject()
    {
        string directory = CreateTempDirectory();
        try
        {
            var model = new NuGetPanelViewModel();
            InMemoryStore store = LoadProject(model, directory);

            model.ExternalSources.Add(new NuGetSourceDefinition { Name = "corp", Url = "https://corp.example.org/v3/index.json", IsEnabled = true });
            model.ExternalSources.Add(new NuGetSourceDefinition { Name = "local", Url = "C:\\feed", IsEnabled = true });

            model.ImportAllSourcesCommand.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(model.SourceItems.Select(item => item.Name),
                    Is.EquivalentTo(new[] { "corp", "local" }),
                    "все внешние источники импортированы в источники проекта");
                Assert.That(store.Items.Select(item => item.Name),
                    Is.EquivalentTo(new[] { "corp", "local" }),
                    "массовый импорт персистится через хук SaveProjectSources");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public void ImportAll_SkipsExistingSources()
    {
        string directory = CreateTempDirectory();
        try
        {
            var corp = new NuGetSourceDefinition { Name = "corp", Url = "https://corp.example.org/v3/index.json", IsEnabled = true };
            var model = new NuGetPanelViewModel();
            InMemoryStore store = LoadProject(model, directory, new[] { corp });

            // Оверлей заполняет SourceItems текущими источниками проекта — как в реальном UI.
            model.OpenSourcesCommand.Execute(null);
            model.ExternalSources.Clear();
            model.ExternalSources.Add(corp);
            model.ExternalSources.Add(new NuGetSourceDefinition { Name = "local", Url = "C:\\feed", IsEnabled = true });

            model.ImportAllSourcesCommand.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(model.SourceItems.Select(item => item.Name),
                    Is.EquivalentTo(new[] { "corp", "local" }));
                Assert.That(store.Items.Select(item => item.Name),
                    Is.EquivalentTo(new[] { "corp", "local" }));
                Assert.That(store.Items.Count(item => item.Name == "corp"), Is.EqualTo(1),
                    "существующий источник не дублируется при массовом импорте");
            });
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }


    private static InMemoryStore LoadProject(NuGetPanelViewModel model, string directory, IEnumerable<NuGetSourceDefinition> sources = null)
    {
        string project = Path.Combine(directory, "Demo.csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup /></Project>");

        var store = new InMemoryStore(sources);
        model.LoadProjectSources = store.Load;
        model.SaveProjectSources = store.Save;
        Assert.That(model.LoadProject(project), Is.True);
        return store;
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "nuget-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class InMemoryStore
    {
        private List<NuGetSourceDefinition> _sources;

        public InMemoryStore(IEnumerable<NuGetSourceDefinition> sources)
        {
            _sources = (sources ?? Enumerable.Empty<NuGetSourceDefinition>()).ToList();
        }

        public IReadOnlyList<NuGetSourceDefinition> Load() => _sources.ToList();

        public void Save(IReadOnlyList<NuGetSourceDefinition> sources) => _sources = sources.ToList();

        public IReadOnlyList<NuGetSourceDefinition> Items => _sources;
    }
}
