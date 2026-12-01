using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RPA.Entities;
using RPA.Helpers;
using RPA.ProjectModel;
using RPA.VsProject;

namespace RPA.Core.Workflow
{
    /// <summary>
    /// Строит loose-сервис для проекта: сканирует XAML-файлы проекта в реестр
    /// <see cref="WorkflowTypeRegistry"/> и решает, включать ли loose-загрузку
    /// (вложенные XAML-процессы без сборки и без DLL).
    /// </summary>
    internal static class LooseXamlProjectService
    {
        /// <summary>
        /// Loose-загрузка включается только для WF-проектов (<c>IsWorkflowProject</c>):
        /// это activity library, где один XAML ссылается на другой по <c>clr-namespace</c>.
        /// Для обычных project.json/class-library проектов оставляем штатный путь дизайнера.
        /// </summary>
        internal static bool ShouldUse(Project project)
        {
            return project != null
                   && project.IsWorkflowProject
                   && !string.IsNullOrWhiteSpace(project.ProjectDirPath);
        }

        /// <summary>
        /// Строит реестр по XAML-файлам проекта. Предпочтительно — из элементов
        /// <c>XamlAppDef</c> в <c>.csproj</c> (ровно те файлы, которые компилируются в workflow);
        /// если их нет — все <c>*.xaml</c> в каталоге проекта вне <c>bin</c>/<c>obj</c>.
        /// </summary>
        internal static WorkflowTypeRegistry BuildRegistry(Project project)
        {
            if (!ShouldUse(project))
            {
                return null;
            }

            WorkflowTypeRegistry registry = WorkflowTypeRegistry.Scan(EnumerateXamlFiles(project));
            registry.CodeTypes = ProjectCodeTypeCatalog.Build(project);
            return registry.Count > 0 ? registry : null;
        }

        /// <summary>
        /// Ищет файл проекта (<c>*.csproj</c>, <c>*.vbproj</c>, <c>*.fsproj</c>) по пути к XAML: сначала в каталоге XAML,
        /// затем вверх по дереву каталогов. Возвращает <c>null</c>, если проект не найден.
        /// </summary>
        internal static string FindProjectFile(string sourceFile)
        {
            if (string.IsNullOrWhiteSpace(sourceFile))
            {
                return null;
            }

            string directory;
            try
            {
                directory = Path.GetDirectoryName(Path.GetFullPath(sourceFile));
            }
            catch (Exception)
            {
                return null;
            }

            while (!string.IsNullOrWhiteSpace(directory))
            {
                string[] projects;
                try
                {
                    projects = FindProjectFiles(directory);
                }
                catch (Exception)
                {
                    return null;
                }

                if (projects.Length > 0)
                {
                    return projects[0];
                }

                DirectoryInfo parent = Directory.GetParent(directory);
                if (parent == null)
                {
                    break;
                }

                directory = parent.FullName;
            }

            return null;
        }
        /// <summary>
        /// Ищет файлы проектов Visual Studio (<c>.csproj</c>, <c>.vbproj</c>, <c>.fsproj</c>)
        /// в каталоге. WF-проекты студии бывают не только C# (<c>RPA-2.vbproj</c>), поэтому
        /// ограничение только <c>.csproj</c> не находит проект и не подготавливает ссылки.
        /// </summary>
        private static string[] FindProjectFiles(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return Array.Empty<string>();
            }

            var projects = new List<string>();

            foreach (string pattern in new[] { "*.csproj", "*.vbproj", "*.fsproj" })
            {
                projects.AddRange(Directory.GetFiles(directory, pattern, SearchOption.TopDirectoryOnly));
            }

            return projects.ToArray();
        }


        /// <summary>
        /// Подготавливает зависимости проекта к loose-открытию XAML: NuGet-пакеты и сборки
        /// (<see cref="NuGetActivityPaletteLoader.EnsureDependencies"/>). Без этого внешние
        /// активности вида <c>clr-namespace:...;assembly=...</c> не находятся штатным
        /// CLR-резолвером <see cref="LooseActivityXamlSchemaContext"/>, и конструктор падает
        /// с <c>XamlObjectWriterException</c> («нельзя создать неизвестный тип»).
        /// Не бросает: подготовка зависимостей — сервисная, её сбой не отменяет открытие XAML.
        /// </summary>
        internal static void EnsureDependenciesForXaml(string sourceFile)
        {
            string projectFile = FindProjectFile(sourceFile);
            if (string.IsNullOrWhiteSpace(projectFile))
            {
                RPA.Logging.Log.Loading(
                    $"[Designer] проект для «{sourceFile}» не найден — зависимости не подготавливаются.",
                    (int)RpaCommon.Enums.LogLevel.Trace);
                return;
            }

            try
            {
                NuGetActivityPaletteLoader.EnsureDependencies(projectFile);
            }
            catch (Exception ex)
            {
                RPA.Logging.Log.Loading(
                    $"LooseXamlProjectService.EnsureDependenciesForXaml: {ErrorText.Of(ex)}",
                    (int)RpaCommon.Enums.LogLevel.Error);
            }
            try
            {
                EnsureProjectReferencesForXaml(projectFile);
            }
            catch (Exception ex)
            {
                RPA.Logging.Log.Loading(
                    $"LooseXamlProjectService.EnsureDependenciesForXaml: ProjectReference: {ErrorText.Of(ex)}",
                    (int)RpaCommon.Enums.LogLevel.Error);
            }
        }
        private static readonly string[] ReferencedSourceExtensions =
        {
            ".cs", ".vb", ".xaml", ".csproj", ".vbproj", ".resx", ".settings"
        };

        /// <summary>
        /// Подготавливает сборки проектов, на которые робот ссылается через
        /// <c>&lt;ProjectReference&gt;</c>. NuGet-подготовка их не покрывает, а XAML-резолвер
        /// для <c>clr-namespace:...;assembly=...</c> требует, чтобы сборка уже была в домене.
        /// Если DLL нет или она устарела — referenced-проект собирается через
        /// <see cref="VsProjectBuilder"/>, затем сборка загружается в домен. Не бросает.
        /// </summary>
        internal static void EnsureProjectReferencesForXaml(string projectFile)
        {
            if (string.IsNullOrWhiteSpace(projectFile) || !File.Exists(projectFile))
            {
                return;
            }

            List<string> references = FindProjectReferences(projectFile);
            if (references.Count == 0)
            {
                return;
            }

            var probeDirectories = new List<string>();
            string robotDirectory = Path.GetDirectoryName(projectFile);
            if (!string.IsNullOrWhiteSpace(robotDirectory))
            {
                probeDirectories.AddRange(RobotAssemblyResolver.GetProbeDirectories(robotDirectory));
            }

            foreach (string referencedProject in references)
            {
                try
                {
                    string assemblyPath = ResolveReferencedAssemblyPath(referencedProject, "Debug");

                    if (IsReferencedProjectOutdated(referencedProject, assemblyPath))
                    {
                        RPA.Logging.Log.Loading(
                            $"[Designer] ProjectReference: сборка «{referencedProject}» отсутствует или устарела — собираю.",
                            (int)RpaCommon.Enums.LogLevel.Info);

                        VsBuildResult build = VsProjectBuilder.Build(referencedProject, "Debug");
                        if (!build.Success)
                        {
                            RPA.Logging.Log.Loading(
                                $"[Designer] ProjectReference: сборка «{referencedProject}» не прошла (код {build.ExitCode})."
                                + Environment.NewLine + string.Join(Environment.NewLine, build.Errors),
                                (int)RpaCommon.Enums.LogLevel.Error);
                            continue;
                        }

                        assemblyPath = ResolveReferencedAssemblyPath(referencedProject, "Debug");
                    }

                    if (string.IsNullOrWhiteSpace(assemblyPath) || !File.Exists(assemblyPath))
                    {
                        RPA.Logging.Log.Loading(
                            $"[Designer] ProjectReference: сборка «{referencedProject}» не найдена в bin\\Debug.",
                            (int)RpaCommon.Enums.LogLevel.Error);
                        continue;
                    }

                    LoadAssemblyIntoDomain(assemblyPath);

                    string referencedDirectory = Path.GetDirectoryName(referencedProject);
                    if (!string.IsNullOrWhiteSpace(referencedDirectory))
                    {
                        probeDirectories.AddRange(RobotAssemblyResolver.GetProbeDirectories(referencedDirectory));
                    }
                }
                catch (Exception ex)
                {
                    RPA.Logging.Log.Loading(
                        $"LooseXamlProjectService.EnsureProjectReferencesForXaml: {ErrorText.Of(ex)}",
                        (int)RpaCommon.Enums.LogLevel.Error);
                }
            }

            if (probeDirectories.Count > 0)
            {
                try
                {
                    RobotAssemblyResolver.Install(AppDomain.CurrentDomain, probeDirectories);
                }
                catch (Exception ex)
                {
                    RPA.Logging.Log.Loading(
                        $"LooseXamlProjectService.EnsureProjectReferencesForXaml: установка резолвера зависимостей не удалась: {ErrorText.Of(ex)}",
                        (int)RpaCommon.Enums.LogLevel.Error);
                }
            }
        }

        /// <summary>Читает <c>&lt;ProjectReference&gt;</c> из файла проекта и возвращает абсолютные пути к проектам-ссылкам.</summary>
        internal static List<string> FindProjectReferences(string projectFile)
        {
            var references = new List<string>();

            if (string.IsNullOrWhiteSpace(projectFile) || !File.Exists(projectFile))
            {
                return references;
            }

            VsProjectInfo info;
            try
            {
                info = VsProjectParser.Parse(projectFile);
            }
            catch (Exception)
            {
                return references;
            }

            if (info?.Items == null)
            {
                return references;
            }

            string projectDirectory = Path.GetDirectoryName(projectFile);
            if (string.IsNullOrWhiteSpace(projectDirectory))
            {
                return references;
            }

            foreach (VsProjectItem item in info.Items)
            {
                if (!string.Equals(item.ItemType, "ProjectReference", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(item.Include))
                {
                    continue;
                }

                string fullPath = Path.IsPathRooted(item.Include)
                    ? item.Include
                    : Path.Combine(projectDirectory, item.Include);

                if (!IsProjectFile(fullPath) || !File.Exists(fullPath))
                {
                    continue;
                }

                references.Add(Path.GetFullPath(fullPath));
            }

            return references.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Имя сборки referenced-проекта и путь к её DLL в выходном каталоге.</summary>
        internal static string ResolveReferencedAssemblyPath(string referencedProjectFile, string configuration = "Debug")
        {
            if (string.IsNullOrWhiteSpace(referencedProjectFile) || !File.Exists(referencedProjectFile))
            {
                return null;
            }

            string config = string.IsNullOrWhiteSpace(configuration) ? "Debug" : configuration;
            VsProjectInfo info;
            try
            {
                info = VsProjectParser.Parse(referencedProjectFile);
            }
            catch (Exception)
            {
                return null;
            }

            string assemblyName = string.IsNullOrWhiteSpace(info?.AssemblyName)
                ? Path.GetFileNameWithoutExtension(referencedProjectFile)
                : info.AssemblyName;

            string projectDirectory = Path.GetDirectoryName(referencedProjectFile);
            if (string.IsNullOrWhiteSpace(projectDirectory))
            {
                return null;
            }

            List<string> directories = GetReferencedOutputDirectories(projectDirectory, config);
            directories.AddRange(RobotAssemblyResolver.GetProbeDirectories(projectDirectory));

            foreach (string directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string candidate = Path.Combine(directory, assemblyName + ".dll");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>Сборка referenced-проекта устарела, если DLL нет или какой-либо исходник проекта новее её.</summary>
        internal static bool IsReferencedProjectOutdated(string referencedProjectFile, string assemblyPath)
        {
            if (string.IsNullOrWhiteSpace(assemblyPath) || !File.Exists(assemblyPath))
            {
                return true;
            }

            string projectDirectory = Path.GetDirectoryName(referencedProjectFile);
            if (string.IsNullOrWhiteSpace(projectDirectory) || !Directory.Exists(projectDirectory))
            {
                return false;
            }

            DateTime assemblyTime = File.GetLastWriteTimeUtc(assemblyPath);

            foreach (string file in Directory.EnumerateFiles(projectDirectory, "*.*", SearchOption.AllDirectories))
            {
                if (IsUnderIgnoredFolder(projectDirectory, file))
                {
                    continue;
                }

                if (!ReferencedSourceExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (File.GetLastWriteTimeUtc(file) > assemblyTime)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Загружает собранную DLL в домен; уже загруженный экземпляр возвращается без дубликата.</summary>
        internal static Assembly LoadAssemblyIntoDomain(string assemblyPath)
        {
            if (string.IsNullOrWhiteSpace(assemblyPath) || !File.Exists(assemblyPath))
            {
                return null;
            }

            string assemblyName = Path.GetFileNameWithoutExtension(assemblyPath);
            Assembly loaded = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(assembly => !assembly.IsDynamic
                    && string.Equals(assembly.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase));

            if (loaded != null)
            {
                RPA.Logging.Log.Loading(
                    $"[Designer] ProjectReference: сборка «{assemblyName}» уже загружена в домен.",
                    (int)RpaCommon.Enums.LogLevel.Trace);
                return loaded;
            }

            RPA.Logging.Log.Loading(
                $"[Designer] ProjectReference: загружаю сборку «{assemblyPath}» в домен.",
                (int)RpaCommon.Enums.LogLevel.Info);
            Assembly assembly = Assembly.Load(File.ReadAllBytes(assemblyPath));

            // Assembly.Load(byte[]) не проставляет Location, поэтому каталог сборки запоминаем явно:
            // иначе сателлитные сборки (X.resources, локализации) не найти в bin\<Config>\<culture>.
            NuGetActivityPaletteLoader.RememberAssemblyDirectory(
                assemblyName,
                Path.GetDirectoryName(assemblyPath));

            return assembly;
        }

        private static List<string> GetReferencedOutputDirectories(string projectDirectory, string configuration)
        {
            var directories = new List<string>();
            string[] platforms = { string.Empty, "x64", "x86" };

            foreach (string platform in platforms)
            {
                string binDirectory = string.IsNullOrEmpty(platform)
                    ? Path.Combine(projectDirectory, "bin", configuration)
                    : Path.Combine(projectDirectory, "bin", platform, configuration);

                if (!Directory.Exists(binDirectory))
                {
                    continue;
                }

                directories.Add(binDirectory);

                try
                {
                    directories.AddRange(Directory.GetDirectories(binDirectory)
                        .Where(dir => Path.GetFileName(dir).StartsWith("net", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(dir => dir, StringComparer.OrdinalIgnoreCase));
                }
                catch (Exception)
                {
                    // Недоступный подкаталог TFM не должен ронять поиск DLL.
                }
            }

            return directories.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static bool IsProjectFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            return path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase);
        }


        internal static IEnumerable<string> EnumerateXamlFiles(Project project)
        {
            var files = new List<string>();

            if (project.Items != null)
            {
                foreach (VsProjectItem item in project.Items)
                {
                    if (!IsXamlItem(item))
                    {
                        continue;
                    }

                    string fullPath = Path.IsPathRooted(item.Include)
                        ? item.Include
                        : Path.Combine(project.ProjectDirPath, item.Include);

                    files.Add(fullPath);
                }
            }

            if (files.Count == 0)
            {
                files.AddRange(Directory
                    .EnumerateFiles(project.ProjectDirPath, "*.xaml", SearchOption.AllDirectories)
                    .Where(path => !IsUnderIgnoredFolder(project.ProjectDirPath, path)));
            }

            return files;
        }

        private static bool IsXamlItem(VsProjectItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Include))
            {
                return false;
            }

            return string.Equals(item.ItemType, "XamlAppDef", StringComparison.OrdinalIgnoreCase)
                   || item.Include.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsUnderIgnoredFolder(string projectDir, string filePath)
        {
            string relative = Path.GetDirectoryName(Path.GetFullPath(filePath));

            if (string.IsNullOrWhiteSpace(relative))
            {
                return false;
            }

            string[] segments = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            return segments.Any(segment =>
                string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "packages", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, ".vs", StringComparison.OrdinalIgnoreCase));
        }
    }
}
