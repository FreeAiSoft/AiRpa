using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml.Linq;
using RPA.Core.Generation;
using RPA.Helpers;
using RPA.Logging;
using RPA.NuGet.Models;
using RPA.NuGet.Services;

namespace RPA.Core.Workflow
{
    /// <summary>
    /// Loads activities from installed NuGet packages into the studio palette without a restart.
    /// <para>
    /// After install (and restore for PackageReference) the assemblies live either in
    /// packages\&lt;id&gt;.&lt;version&gt;\lib\&lt;tfm&gt; (packages.config) or in the global NuGet folder
    /// %NUGET_PACKAGES% / %USERPROFILE%\.nuget\packages\&lt;id&gt;\&lt;version&gt;\lib\&lt;tfm&gt;. Every DLL is
    /// inspected for Activity subclasses and registered in StudioActivityPalette.
    /// </para>
    /// <para>
    /// Package assemblies often depend on sibling assemblies shipped in the same lib folder
    /// (ActivityLibraryBase.dll, RpaCommon.dll) or on transitive packages. A permanent
    /// AssemblyResolve handler loads those dependencies while the palette is scanned and later, when the toolbox lazily resolves its items.
    /// </para>
    /// </summary>
    internal sealed class NuGetActivityPaletteLoader
    {
        private sealed class PackageLib
        {
            public string LibDirectory;
        }

        /// <summary>
        /// Результат пересинхронизации пакетных активностей: сколько типов добавилось и сколько
        /// исчезло относительно предыдущего набора пакетных активностей палитры.
        /// </summary>
        internal sealed class NuGetPaletteScanResult
        {
            internal NuGetPaletteScanResult(int added, int removed)
            {
                Added = added;
                Removed = removed;
            }

            /// <summary>Число типов активностей, добавленных в палитру.</summary>
            internal int Added { get; }

            /// <summary>Число типов активностей, удалённых из палитры.</summary>
            internal int Removed { get; }

            /// <summary>Состав пакетных активностей изменился (добавление или удаление).</summary>
            internal bool Changed => Added != 0 || Removed != 0;
        }

        private static readonly object ResolverSyncRoot = new object();
        private static int _resolverSubscribeCount;
        private static List<string> _resolverSearchDirectories = new List<string>();
        private static string _resolverFallbackRoot;

        /// <summary>Обработчик поиска пакетных сборок установлен в текущем домене.</summary>
        internal static bool IsResolverInstalled => _resolverSubscribeCount > 0;

        private static void Trace(Action<string> trace, string message)
        {
            Emit(trace, (int)RpaCommon.Enums.LogLevel.Trace, message);
        }

        private static void Info(Action<string> trace, string message)
        {
            Emit(trace, (int)RpaCommon.Enums.LogLevel.Info, message);
        }

        private static void Warn(Action<string> trace, string message)
        {
            Emit(trace, (int)RpaCommon.Enums.LogLevel.Warn, message);
        }

        private static void Error(Action<string> trace, string message)
        {
            Emit(trace, (int)RpaCommon.Enums.LogLevel.Error, message);
        }

        private static void Emit(Action<string> trace, int level, string message)
        {
            trace?.Invoke(message);
            RPA.Logging.Log.Loading(message, level);
        }

        /// <summary>
        /// Ставит постоянный обработчик <c>AssemblyResolve</c>, который ищет сборки пакетов
        /// в их <c>lib</c>-каталогах. Подписка не снимается после сканирования: палитра и дизайнер
        /// резолвят типы лениво (уже после <c>LoadFromProject</c>), и без живого обработчика
        /// <c>ToolboxItemWrapper.ResolveToolboxItem</c> падает с <c>FileNotFoundException</c>.
        /// </summary>
        private static void InstallResolver(IEnumerable<string> searchDirectories, string fallbackRoot)
        {
            lock (ResolverSyncRoot)
            {
                _resolverSearchDirectories = (searchDirectories ?? Enumerable.Empty<string>()).ToList();
                _resolverFallbackRoot = fallbackRoot;

                Log.Loading(
                    $"[Designer] резолвер зависимостей установлен: {_resolverSearchDirectories.Count} каталогов, fallback={fallbackRoot ?? "<нет>"}",
                    (int)RpaCommon.Enums.LogLevel.Info);

                if (_resolverSubscribeCount > 0)
                {
                    return;
                }

                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
                _resolverSubscribeCount++;
            }
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            // RPA — штатная хозяйская сборка: при каждом резолве она шумит трассой запроса,
            // поэтому запрос не логируем (ошибки в catch ниже по-прежнему пишутся).
            string simpleName = args?.Name?.Split(',')[0];
            if (!string.Equals(simpleName, "RPA", StringComparison.OrdinalIgnoreCase))
            {
                Log.Loading($"[Designer] запрос зависимости: «{args?.Name}»", (int)RpaCommon.Enums.LogLevel.Trace);
            }

            try
            {
                return ResolveAssembly(args?.Name, _resolverSearchDirectories, _resolverFallbackRoot);
            }
            catch (Exception ex)
            {
                Log.Loading(
                    $"[Designer] ошибка резолва зависимости «{args?.Name}»: {ErrorText.Of(ex)}",
                    (int)RpaCommon.Enums.LogLevel.Error);
                return null;
            }
        }

        /// <summary>Сканирует пакеты проекта и пересинхронизирует пакетные активности палитры.</summary>
        internal NuGetPaletteScanResult LoadFromProject(string projectPath)
        {
            if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
            {
                Log.Loading("[Palette] LoadFromProject: файл проекта не найден — палитра пакетов не обновляется.", (int)RpaCommon.Enums.LogLevel.Trace);
                return Empty;
            }

            NuGetProjectPackages project;
            try
            {
                project = NuGetProjectConfig.Load(projectPath);
            }
            catch (Exception ex)
            {
                Log.Loading($"[Palette] не удалось прочитать пакеты проекта «{projectPath}»: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Error);
                return Empty;
            }

            if (project == null)
            {
                Log.Loading("[Palette] LoadFromProject: пакеты проекта не прочитаны.", (int)RpaCommon.Enums.LogLevel.Trace);
                return Empty;
            }

            string projectDir = Path.GetDirectoryName(projectPath) ?? string.Empty;
            PackageLibraries libraries = BuildPackageLibraries(project, projectDir, null);

            if (libraries.Targets.Count == 0)
            {
                InstallResolver(Array.Empty<string>(), null);
                return Synchronize(Array.Empty<ActivityPaletteCategory>());
            }

            InstallResolver(libraries.SearchDirectories, libraries.FallbackRoot);

            var newCategories = new List<ActivityPaletteCategory>();
            {
                // Pre-load every co-located assembly so GetTypes() can resolve base classes and
                // argument types that live in the same lib folder (ActivityLibraryBase, RpaCommon, ...).
                foreach (PackageLib target in libraries.Targets)
                {
                    foreach (string dllPath in Directory.GetFiles(target.LibDirectory, "*.dll", SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            _ = LoadWithoutDuplicating(dllPath);
                        }
                        catch (Exception ex)
                        {
                            Log.Loading($"[Palette] предзагрузка пропущена «{dllPath}»: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Error);
                        }
                    }
                }

                foreach (PackageLib target in libraries.Targets)
                {
                    foreach (string dllPath in Directory.GetFiles(target.LibDirectory, "*.dll", SearchOption.TopDirectoryOnly))
                    {
                        ActivityPaletteCategory category = BuildCategory(dllPath);
                        if (category != null)
                        {
                            newCategories.Add(category);
                        }
                    }
                }
            }

            return Synchronize(newCategories);
        }

        internal static Assembly ResolveAssembly(string fullName, List<string> searchDirectories, string fallbackRoot)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                Log.Loading("[Designer] резолв зависимости: пустой запрос — пропущен.", (int)RpaCommon.Enums.LogLevel.Trace);
                return null;
            }

            string simpleName = fullName.Split(',')[0];

            // Уже загруженная в домен сборка возвращается как есть: вторая копия того же типа из
            // lib-папки пакета даёт InvalidCastException (LoadFrom-контекст против Default-контекста).
            Assembly loaded = FindLoaded(simpleName);
            if (loaded != null)
            {
                Log.Loading($"[Designer] зависимость «{simpleName}» уже загружена в домен ({loaded.FullName}).", (int)RpaCommon.Enums.LogLevel.Trace);
                return loaded;
            }

            // Сателлитная сборка (X.resources) живёт рядом с уже загруженной базовой сборкой X, а не в
            // lib-каталогах пакетов. Разрешаем её до общего поиска, чтобы не сыпать Warning'ами и чтобы
            // ResourceManager нашёл локализацию активностей (например, ru-RU для Activities.Debug).
            if (simpleName.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
            {
                Assembly satellite = ResolveSatelliteAssembly(fullName, simpleName);
                if (satellite != null)
                {
                    return satellite;
                }

                // ResourceManager штатно откатывается на нейтральные ресурсы: это не ошибка.
                Log.Loading(
                    $"[Designer] сателлит «{simpleName}» не найден — используется нейтральная локализация.",
                    (int)RpaCommon.Enums.LogLevel.Trace);
                return null;
            }

            // Хозяйские сборки студии из пакетов не подменяем (та же защита, что у RobotAssemblyResolver).
            if (IsHostOwnedAssemblyName(simpleName))
            {
                // RPA — штатная хозяйская сборка: резолв завершается «как есть», без шума в логе.
                if (!string.Equals(simpleName, "RPA", StringComparison.OrdinalIgnoreCase))
                {
                    Log.Loading($"[Designer] зависимость «{simpleName}» — сборка хоста, из пакетов не подменяется.", (int)RpaCommon.Enums.LogLevel.Trace);
                }
                return null;
            }

            // Fast path: dependency ships next to the package assemblies.
            if (searchDirectories != null)
            {
                foreach (string directory in searchDirectories)
                {
                    string candidate = Path.Combine(directory, simpleName + ".dll");
                    if (File.Exists(candidate))
                    {
                        try
                        {
                            Assembly assembly = LoadWithoutDuplicating(candidate);
                            Log.Loading($"[Designer] зависимость «{simpleName}» загружена из «{candidate}».", (int)RpaCommon.Enums.LogLevel.Trace);
                            return assembly;
                        }
                        catch (Exception ex)
                        {
                            Log.Loading($"[Designer] не удалось загрузить «{candidate}» для «{simpleName}»: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Error);
                        }
                    }
                }
            }

            // Fallback: transitive dependency lives in another package (packages\ or global cache).
            if (!string.IsNullOrWhiteSpace(fallbackRoot) && Directory.Exists(fallbackRoot))
            {
                try
                {
                    string found = Directory.GetFiles(fallbackRoot, simpleName + ".dll", SearchOption.AllDirectories)
                        .FirstOrDefault();
                    if (found != null)
                    {
                        Assembly assembly = LoadWithoutDuplicating(found);
                        Log.Loading($"[Designer] зависимость «{simpleName}» найдена в fallback и загружена из «{found}».", (int)RpaCommon.Enums.LogLevel.Trace);
                        return assembly;
                    }
                }
                catch (Exception ex)
                {
                    Log.Loading($"[Designer] поиск «{simpleName}» в fallback «{fallbackRoot}» не удался: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Error);
                }
            }

            Log.Loading(
                $"[Designer] зависимость «{simpleName}» не загружена: файл не найден в каталогах пакетов и fallback.",
                (int)RpaCommon.Enums.LogLevel.Warn);

            return null;
        }

        /// <summary>
        /// Разрешает сателлитную (локализационную) сборку <c>X.resources</c> рядом с уже загруженной
        /// базовой сборкой <c>X</c>: <c>&lt;dir&gt;\&lt;culture&gt;\&lt;simpleName&gt;.dll</c>, где <c>dir</c> — каталог,
        /// из которого базовая сборка была загружена. Для сборок, загруженных из байтов
        /// (<c>Assembly.Load(byte[])</c>, у них пустой <see cref="Assembly.Location"/>), каталог берётся
        /// из реестра <see cref="RememberAssemblyDirectory"/>.
        /// Возвращает <c>null</c>, если базовая сборка не загружена или сателлит не найден.
        /// </summary>
        private static Assembly ResolveSatelliteAssembly(string fullName, string simpleName)
        {
            string baseName = simpleName.Substring(0, simpleName.Length - ".resources".Length);
            Assembly baseAssembly = FindLoaded(baseName);
            if (baseAssembly == null)
            {
                return null;
            }

            string baseDirectory = null;
            try
            {
                baseDirectory = Path.GetDirectoryName(baseAssembly.Location);
            }
            catch (Exception)
            {
                baseDirectory = null;
            }

            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                baseDirectory = GetRememberedAssemblyDirectory(baseName);
            }

            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                return null;
            }

            string culture;
            try
            {
                culture = new AssemblyName(fullName).CultureName;
            }
            catch (Exception)
            {
                return null;
            }

            // ru-RU -> сначала ru-RU, затем ru (та же цепочка фолбэка, что и у ResourceManager).
            foreach (string candidateCulture in GetCultureCandidates(culture))
            {
                string candidate = Path.Combine(baseDirectory, candidateCulture, simpleName + ".dll");
                if (!File.Exists(candidate))
                {
                    continue;
                }

                try
                {
                    Assembly satellite = LoadWithoutDuplicating(candidate);
                    Log.Loading(
                        $"[Designer] сателлит «{simpleName}» загружен из «{candidate}».",
                        (int)RpaCommon.Enums.LogLevel.Trace);
                    return satellite;
                }
                catch (Exception ex)
                {
                    Log.Loading(
                        $"[Designer] не удалось загрузить сателлит «{candidate}» для «{simpleName}»: {ErrorText.Of(ex)}",
                        (int)RpaCommon.Enums.LogLevel.Error);
                }
            }

            return null;
        }

        /// <summary>Возвращает цепочку культур для фолбэка сателлита: «ru-RU» → «ru» → конец.</summary>
        private static IEnumerable<string> GetCultureCandidates(string culture)
        {
            if (string.IsNullOrWhiteSpace(culture))
            {
                yield break;
            }

            yield return culture;

            int dash = culture.IndexOf('-');
            if (dash > 0)
            {
                yield return culture.Substring(0, dash);
            }
        }

        /// <summary>
        /// Реестр каталогов сборок, загруженных из байтов: их <see cref="Assembly.Location"/> пуст,
        /// поэтому каталог сателлита приходится запоминать отдельно.
        /// </summary>
        private static readonly Dictionary<string, string> LoadedAssemblyDirectories =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Запоминает каталог, из которого сборка была загружена, для поиска её сателлитов.</summary>
        internal static void RememberAssemblyDirectory(string simpleName, string directory)
        {
            if (string.IsNullOrWhiteSpace(simpleName) || string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            lock (LoadedAssemblyDirectories)
            {
                LoadedAssemblyDirectories[simpleName] = directory;
            }
        }

        private static string GetRememberedAssemblyDirectory(string simpleName)
        {
            if (string.IsNullOrWhiteSpace(simpleName))
            {
                return null;
            }

            lock (LoadedAssemblyDirectories)
            {
                return LoadedAssemblyDirectories.TryGetValue(simpleName, out string directory) ? directory : null;
            }
        }

        /// <summary>
        /// Возвращает уже загруженную в домен сборку по простому имени, либо <c>null</c>.
        /// Сравнение по <see cref="AssemblyName.Name"/> без учёта регистра.
        /// </summary>
        private static Assembly FindLoaded(string simpleName)
        {
            if (string.IsNullOrWhiteSpace(simpleName))
            {
                return null;
            }

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (string.Equals(assembly.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
                    {
                        return assembly;
                    }
                }
                catch (Exception)
                {
                    // Динамические или повреждённые сборки пропускаем.
                }
            }

            return null;
        }

        /// <summary>
        /// Загружает сборку без создания второй копии уже загруженного типа: если сборка с тем же
        /// именем уже есть в домене, возвращается она, иначе — <see cref="Assembly.LoadFrom(string)"/>.
        /// </summary>
        private static Assembly LoadWithoutDuplicating(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            Assembly loaded = FindLoaded(Path.GetFileNameWithoutExtension(path));
            return loaded ?? Assembly.LoadFrom(path);
        }

        private static readonly string[] PackageLoaderHostExactNames =
        {
            "mscorlib", "WindowsBase", "PresentationCore", "PresentationFramework", "ReachFramework",
            "Accessibility", "UIAutomationClient", "UIAutomationTypes", "WindowsFormsIntegration",
            "ActivityLibraryBase", "ActivitiesTracker", "RpaCommon", "LogControlLibrary", "FW.EasyMvvm", "EasyMvvm",
            "MaterialDesignThemes", "MaterialDesignColors", "Material.Icons", "Material.Icons.WPF"
        };

        private static readonly string[] StudioActivityExactNames =
        {
            "Activities", "Activities.Browser", "Activities.Debug", "Activities.Files", "Activities.Flow", "Activities.OS"
        };

        private static readonly string[] PackageLoaderHostPrefixes =
        {
            "System", "Microsoft", "Presentation", "RPA", "Rpa", "FW",
            "AvalonDock", "ICSharpCode", "MahApps", "Material", "ControlzEx", "NuGet"
        };
        /// <summary>Хозяйская сборка студии — из пакетов робота не загружается.</summary>
        internal static bool IsHostOwnedAssemblyName(string simpleName)
        {
            return IsHostOwnedAssemblyName(simpleName, StudioSettings.LoadBuiltinActivities);
        }

        internal static bool IsHostOwnedAssemblyName(string simpleName, bool loadBuiltinActivities)
        {
            if (string.IsNullOrWhiteSpace(simpleName))
            {
                return true;
            }

            if (StudioActivityExactNames.Contains(simpleName, StringComparer.OrdinalIgnoreCase))
            {
                return loadBuiltinActivities;
            }

            if (PackageLoaderHostExactNames.Contains(simpleName, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (string prefix in PackageLoaderHostPrefixes)
            {
                if (string.Equals(simpleName, prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (simpleName.Length > prefix.Length
                    && simpleName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && (simpleName[prefix.Length] == '.' || simpleName[prefix.Length] == '_'))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Подготавливает зависимости NuGet-пакетов проекта к открытию XAML в конструкторе:
        /// ставит постоянный <see cref="AppDomain.AssemblyResolve"/> и предзагружает DLL прямых и
        /// транзитивных зависимостей (packages.config). Не сканирует активности и не трогает палитру.
        /// </summary>
        internal static Task EnsureDependenciesAsync(string projectPath, Action<string> trace = null)
        {
            return Task.Run(() => EnsureDependencies(projectPath, trace));
        }

        internal static void EnsureDependencies(string projectPath, Action<string> trace = null)
        {
            Info(trace, $"[Designer] EnsureDependencies: {projectPath}");
            if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
            {
                Warn(trace, "[Designer] EnsureDependencies: файл проекта не найден — зависимости не подготавливаются");
                return;
            }

            NuGetProjectPackages project;
            try
            {
                project = NuGetProjectConfig.Load(projectPath);
            }
            catch (Exception ex)
            {
                Error(trace, $"[Designer] EnsureDependencies: не удалось прочитать пакеты проекта: {ErrorText.Of(ex)}");
                return;
            }

            if (project == null)
            {
                Warn(trace, "[Designer] EnsureDependencies: пакеты проекта не прочитаны — зависимости не подготавливаются");
                return;
            }

            string projectDir = Path.GetDirectoryName(projectPath) ?? string.Empty;
            PackageLibraries libraries = BuildPackageLibraries(project, projectDir, trace);

            InstallResolver(libraries.SearchDirectories, libraries.FallbackRoot);

            foreach (PackageLib target in libraries.Targets)
            {
                string[] dlls;
                try
                {
                    dlls = Directory.GetFiles(target.LibDirectory, "*.dll", SearchOption.TopDirectoryOnly);
                }
                catch (Exception ex)
                {
                    Warn(trace, $"[Designer] каталог lib пакета не прочитан «{target.LibDirectory}»: {ErrorText.Of(ex)}");
                    continue;
                }

                foreach (string dllPath in dlls)
                {
                    try
                    {
                        _ = LoadWithoutDuplicating(dllPath);
                        Trace(trace, $"[Designer] предзагрузка: {Path.GetFileName(dllPath)} ({dllPath})");
                    }
                    catch (Exception ex)
                    {
                        Error(trace, $"[Designer] предзагрузка пропущена {Path.GetFileName(dllPath)}: {ErrorText.Of(ex)}");
                    }
                }
            }
        }

        private sealed class PackageLibraries
        {
            internal List<PackageLib> Targets;
            internal List<string> SearchDirectories;
            internal string FallbackRoot;
        }

        private static PackageLibraries BuildPackageLibraries(NuGetProjectPackages project, string projectDir, Action<string> trace)
        {
            string fallbackRoot = project.IsSdkStyle
                ? GetGlobalPackageRoot()
                : Path.Combine(projectDir, "packages");

            var targets = new List<PackageLib>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddPackage(string id, string version)
            {
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version))
                {
                    return;
                }

                if (!visited.Add(id + "|" + version))
                {
                    return;
                }

                string libDirectory = FindLibDirectory(project, projectDir, id, version);
                if (libDirectory != null)
                {
                    targets.Add(new PackageLib { LibDirectory = libDirectory });
                    Trace(trace, $"[Designer] пакет {id} {version}: lib {libDirectory}");
                }
                else
                {
                    Warn(trace, $"[Designer] пакет {id} {version}: lib-каталог не найден (targetFramework={project.TargetFramework ?? "?"})");
                }

                if (!project.IsSdkStyle)
                {
                    foreach (NuGetPackageDependency dependency in ReadPackageDependencies(fallbackRoot, id, version, project.TargetFramework))
                    {
                        string resolved = ResolveInstalledPackageVersion(fallbackRoot, dependency.Id, dependency.VersionRange);
                        if (!string.IsNullOrWhiteSpace(resolved))
                        {
                            Trace(trace, $"[Designer] транзитивная зависимость {dependency.Id} ({dependency.VersionRange}) -> {resolved}");
                            AddPackage(dependency.Id, resolved);
                        }
                        else
                        {
                            Warn(trace, $"[Designer] транзитивная зависимость {dependency.Id} ({dependency.VersionRange}) не найдена в {fallbackRoot}");
                        }
                    }
                }
            }

            foreach (NuGetPackageReference package in project.Packages)
            {
                AddPackage(package.Id, package.Version);
            }

            return new PackageLibraries
            {
                Targets = targets,
                SearchDirectories = targets.Select(t => t.LibDirectory).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                FallbackRoot = fallbackRoot
            };
        }

        private static List<NuGetPackageDependency> ReadPackageDependencies(string packagesRoot, string id, string version, string targetFramework)
        {
            var result = new List<NuGetPackageDependency>();
            string packageDir = Path.Combine(packagesRoot, id + "." + version);
            if (!Directory.Exists(packageDir))
            {
                return result;
            }

            string[] nuspecs;
            try
            {
                nuspecs = Directory.GetFiles(packageDir, "*.nuspec", SearchOption.TopDirectoryOnly);
            }
            catch (Exception ex)
            {
                Log.Loading($"[Designer] каталог пакета не прочитан «{packageDir}»: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Warn);
                return result;
            }

            foreach (string nuspec in nuspecs)
            {
                try
                {
                    ReadNuspecDependencies(nuspec, targetFramework, result);
                }
                catch (Exception ex)
                {
                    Log.Loading($"[Designer] nuspec не прочитан «{nuspec}»: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Warn);
                }
            }

            return result;
        }

        private static void ReadNuspecDependencies(string nuspecPath, string targetFramework, List<NuGetPackageDependency> result)
        {
            XDocument document = XDocument.Load(nuspecPath);
            XElement dependencies = document.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "dependencies");
            if (dependencies == null)
            {
                return;
            }

            List<XElement> groups = dependencies.Elements()
                .Where(e => e.Name.LocalName == "group")
                .ToList();

            XElement group = SelectDependencyGroup(groups, targetFramework);
            if (group != null)
            {
                foreach (XElement dependency in group.Elements().Where(e => e.Name.LocalName == "dependency"))
                {
                    AddDependency(result, dependency);
                }

                return;
            }

            foreach (XElement dependency in dependencies.Elements().Where(e => e.Name.LocalName == "dependency"))
            {
                AddDependency(result, dependency);
            }
        }

        private static void AddDependency(List<NuGetPackageDependency> result, XElement dependency)
        {
            string id = (string)dependency.Attribute("id");
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }

            result.Add(new NuGetPackageDependency
            {
                Id = id,
                VersionRange = (string)dependency.Attribute("version") ?? string.Empty
            });
        }

        private static XElement SelectDependencyGroup(List<XElement> groups, string targetFramework)
        {
            if (groups == null || groups.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(targetFramework))
            {
                XElement exact = groups.FirstOrDefault(group =>
                    string.Equals((string)group.Attribute("targetFramework"), targetFramework, StringComparison.OrdinalIgnoreCase));
                if (exact != null)
                {
                    return exact;
                }
            }

            return groups.FirstOrDefault(group => (string)group.Attribute("targetFramework") == null);
        }

        private static string ResolveInstalledPackageVersion(string packagesRoot, string id, string versionRange)
        {
            if (string.IsNullOrWhiteSpace(packagesRoot) || !Directory.Exists(packagesRoot) || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            string prefix = id + ".";
            string[] directories;
            try
            {
                directories = Directory.GetDirectories(packagesRoot, prefix + "*", SearchOption.TopDirectoryOnly);
            }
            catch (Exception)
            {
                return null;
            }

            List<string> versions = directories
                .Select(Path.GetFileName)
                .Where(name => name != null && name.Length > prefix.Length)
                .Select(name => name.Substring(prefix.Length))
                .ToList();

            string matched = versions
                .Where(version => MatchesVersionRange(version, versionRange))
                .OrderByDescending(TryParseVersion)
                .FirstOrDefault();

            return matched ?? versions.OrderByDescending(TryParseVersion).FirstOrDefault();
        }

        private static bool MatchesVersionRange(string version, string range)
        {
            if (string.IsNullOrWhiteSpace(range))
            {
                return true;
            }

            string lower = range.Trim().TrimStart('[', '(').Trim();
            int comma = lower.IndexOf(',');
            if (comma >= 0)
            {
                lower = lower.Substring(0, comma).Trim();
            }

            lower = lower.TrimEnd(']', ')').Trim();
            if (lower.Length == 0)
            {
                return true;
            }

            if (Version.TryParse(lower, out Version minimum)
                && Version.TryParse(version, out Version installed))
            {
                return installed >= minimum;
            }

            return string.Equals(version, lower, StringComparison.OrdinalIgnoreCase);
        }

        private static Version TryParseVersion(string text)
        {
            return Version.TryParse(text, out Version version) ? version : new Version(0, 0);
        }

        private static string FindLibDirectory(NuGetProjectPackages project, string projectDir, string id, string version)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version))
                return null;

            string packageRoot = project.IsSdkStyle
                ? GetGlobalPackageRoot(id, version)
                : Path.Combine(projectDir, "packages", id + "." + version);

            string libRoot = Path.Combine(packageRoot, "lib");
            if (!Directory.Exists(libRoot))
                return null;

            string[] candidates = new[]
            {
                project.TargetFramework,
                "net472",
                "net48",
                "net462",
                "netstandard2.0",
                "netstandard2.1"
            };

            foreach (string candidate in candidates.Where(candidate => !string.IsNullOrWhiteSpace(candidate)))
            {
                string directory = Path.Combine(libRoot, candidate);
                if (Directory.Exists(directory))
                    return directory;
            }

            // Exotic TFM: take the first folder that actually contains DLLs.
            return Directory.GetDirectories(libRoot)
                .FirstOrDefault(directory =>
                    Directory.GetFiles(directory, "*.dll", SearchOption.TopDirectoryOnly).Length > 0);
        }

        private static string GetGlobalPackageRoot()
        {
            string root = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrWhiteSpace(root))
            {
                root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".nuget",
                    "packages");
            }

            return root;
        }

        private static string GetGlobalPackageRoot(string id, string version)
        {
            return Path.Combine(GetGlobalPackageRoot(), id.ToLowerInvariant(), version.ToLowerInvariant());
        }

        private static readonly NuGetPaletteScanResult Empty = new NuGetPaletteScanResult(0, 0);

        private static NuGetPaletteScanResult Synchronize(IReadOnlyList<ActivityPaletteCategory> newCategories)
        {
            Type[] before = StudioActivityPalette.PackageCategories()
                .SelectMany(category => category.Types)
                .Distinct()
                .ToArray();

            Type[] after = (newCategories ?? Array.Empty<ActivityPaletteCategory>())
                .SelectMany(category => category.Types)
                .Distinct()
                .ToArray();

            int added = after.Count(type => !before.Contains(type));
            int removed = before.Count(type => !after.Contains(type));

            Type[] removedTypes = before.Where(type => !after.Contains(type)).ToArray();

            StudioActivityPalette.ReplacePackageLibraries(newCategories);
            ActivityPaletteRegistry.InvalidateTypes(removedTypes);
            StudioActivityCatalog.InvalidateDefault();

            return new NuGetPaletteScanResult(added, removed);
        }

        private static ActivityPaletteCategory BuildCategory(string dllPath)
        {
            Assembly assembly;
            try
            {
                assembly = LoadWithoutDuplicating(dllPath);
                if (assembly == null)
                {
                    return null;
                }
            }
            catch (Exception)
            {
                return null;
            }

            IReadOnlyList<Type> activityTypes;
            try
            {
                activityTypes = StudioActivityPalette.ActivityTypesOf(assembly);
            }
            catch (Exception ex)
            {
                Log.Loading($"[Palette] пропущена «{dllPath}»: {ErrorText.Of(ex)}", (int)RpaCommon.Enums.LogLevel.Warn);
                NuGetLog.Warn("Palette scan skipped " + dllPath + ": " + ex.GetBaseException().Message);
                return null;
            }
            if (activityTypes.Count == 0)
                return null;

            // Category = assembly file name without extension (Activities.Browser.dll -> Activities.Browser).
            string category = Path.GetFileNameWithoutExtension(dllPath);
            return new ActivityPaletteCategory(category, activityTypes);
        }
    }
}