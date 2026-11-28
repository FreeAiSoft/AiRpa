using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NuGet.Versioning;
using RPA.NuGet.Models;

namespace RPA.NuGet.Services
{
    /// <summary>
    /// Установка, обновление и удаление пакетов проекта одной операцией: скачивание <c>.nupkg</c>
    /// (только для <c>packages.config</c>-проектов), правка файла проекта и, по требованию,
    /// <c>msbuild -t:restore</c>.
    /// <para>
    /// Правка XML сама по себе не делает проект рабочим — сборка падает, пока не выполнен restore
    /// (список пакетов в <c>obj\project.assets.json</c> отсутствует). Поэтому restore вынесен в
    /// отдельный метод: панель вызывает его, только если пользователь включил опцию в «Options».
    /// </para>
    /// </summary>
    public class NuGetInstallService
    {
        private const int RestoreTimeoutMilliseconds = 5 * 60 * 1000;

        private readonly NuGetPackageDownloader _downloader;
        private readonly NuGetSourcesService _sources;

        public NuGetInstallService(NuGetPackageDownloader downloader = null, NuGetSourcesService sources = null)
        {
            _downloader = downloader ?? new NuGetPackageDownloader();
            _sources = sources ?? new NuGetSourcesService();
        }

        /// <summary>Ставит (или меняет) версию пакета в проекте.</summary>
        public async Task InstallAsync(
            NuGetProjectPackages project,
            string id,
            string version,
            NuGetSearchService search = null,
            CancellationToken cancellationToken = default)
        {
            if (project == null)
                throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Package id is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(version))
                throw new ArgumentException("Package version is required.", nameof(version));

            NuGetLog.Info("Install " + id + " " + version + " (sdk=" + project.IsSdkStyle + ") project=" + project.ProjectPath
                          + " source=" + (search != null ? search.SourceUrl : "none"));
            if (project.IsSdkStyle)
            {
                // PackageReference: транзитивные зависимости разрешает msbuild restore —
                // в csproj добавляется только прямая ссылка, иначе restore и проект разойдутся.
                NuGetProjectConfig.Add(project, id, version);
                NuGetProjectConfig.Save(project);
                return;
            }

            byte[] nupkg = await DownloadNupkgAsync(search, id, version, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _downloader.Extract(nupkg, id, version, GetPackagesFolder(project));
            PublishToLocalFeed(project, id, version, nupkg, search);
            NuGetProjectConfig.Add(project, id, version);

            var processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NuGetPackageReference package in project.Packages)
                processed.Add(package.Id);

            foreach (NuGetPackageDependency dependency in _downloader.ReadDependencies(nupkg, project.TargetFramework))
                await InstallDependencyRecursiveAsync(project, dependency, search, processed, cancellationToken).ConfigureAwait(false);

            NuGetProjectConfig.Save(project);
        }

        /// <summary>Скачивает <c>.nupkg</c> из выбранного источника; без него — ошибка (фолбэка нет).</summary>
        private async Task<byte[]> DownloadNupkgAsync(
            NuGetSearchService search,
            string id,
            string version,
            CancellationToken cancellationToken)
        {
            if (search == null)
                throw new InvalidOperationException("No package source selected.");

            NuGetLog.Info("DownloadNupkg " + id + " " + version + " from source " + search.SourceUrl);
            byte[] fromSource = await search.DownloadNupkgAsync(id, version, cancellationToken).ConfigureAwait(false);
            if (fromSource != null && fromSource.Length > 0)
                return fromSource;

            throw new InvalidOperationException(
                "Package " + id + " " + version + " is not available in the selected source (" + search.SourceUrl + ").");
        }

        /// <summary>
        /// Ставит транзитивную зависимость и рекурсивно её зависимости (packages.config-проекты).
        /// Уже присутствующие в проекте пакеты не трогаются, чтобы не откатывать более новую версию.
        /// </summary>
        private async Task InstallDependencyRecursiveAsync(
            NuGetProjectPackages project,
            NuGetPackageDependency dependency,
            NuGetSearchService search,
            HashSet<string> processed,
            CancellationToken cancellationToken)
        {
            if (dependency == null || string.IsNullOrWhiteSpace(dependency.Id))
                return;
            if (processed.Contains(dependency.Id))
                return;

            processed.Add(dependency.Id);

            string version = await ResolveDependencyVersionAsync(dependency, search).ConfigureAwait(false);
            if (version == null)
            {
                NuGetLog.Info("Dependency " + dependency.Id + " (" + dependency.VersionRange + ") not resolved; left to restore.");
                return;
            }

            byte[] nupkg = await DownloadNupkgAsync(search, dependency.Id, version, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _downloader.Extract(nupkg, dependency.Id, version, GetPackagesFolder(project));
            NuGetProjectConfig.Add(project, dependency.Id, version);
            PublishToLocalFeed(project, dependency.Id, version, nupkg, search);

            foreach (NuGetPackageDependency child in _downloader.ReadDependencies(nupkg, project.TargetFramework))
                await InstallDependencyRecursiveAsync(project, child, search, processed, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Кладёт скачанный <c>.nupkg</c> в локальный NuGet-источник решения и разрешает пакет через
        /// <c>&lt;packageSourceMapping&gt;</c>. Это нужно, чтобы Visual Studio после установки в студии
        /// могла восстановить проект обычным restore: пакет уже лежит в источнике, а маппинг направляет
        /// VS в него, а не на nuget.org. Для удалённого источника пакет не публикуется — restore берёт
        /// его из исходного канала.
        /// </summary>
        private void PublishToLocalFeed(
            NuGetProjectPackages project,
            string id,
            string version,
            byte[] nupkg,
            NuGetSearchService search)
        {
            if (nupkg == null || nupkg.Length == 0)
                return;

            if (search == null || !search.IsLocal)
            {
                NuGetLog.Info("Selected source is remote; package " + id + " " + version + " not published to local feed.");
                return;
            }

            string projectDir = Path.GetDirectoryName(project?.ProjectPath) ?? string.Empty;
            LocalFeed feed = ResolveLocalFeed(projectDir, search);
            if (feed == null || string.IsNullOrWhiteSpace(feed.Path))
            {
                NuGetLog.Info("Local feed not resolved for source " + (search?.SourceUrl ?? "<none>") + "; package " + id + " " + version + " not published.");
                return;
            }

            try
            {
                Directory.CreateDirectory(feed.Path);
                string packageFile = Path.Combine(feed.Path, id + "." + version + ".nupkg");
                File.WriteAllBytes(packageFile, nupkg);
                NuGetLog.Info("Published " + id + " " + version + " to local feed " + feed.Path);

                if (string.IsNullOrWhiteSpace(feed.SourceKey))
                {
                    NuGetLog.Info("Local feed source key is unknown; source mapping skipped for " + id + ".");
                    return;
                }

                _sources.AddSourceMapping(projectDir, feed.SourceKey, id);
            }
            catch (Exception ex)
            {
                NuGetLog.Warn("Failed to publish " + id + " " + version + " to local feed " + feed.Path + ": " + ex.Message);
            }
        }

        /// <summary>Находит локальный feed, который видит Visual Studio, и его ключ в NuGet.Config.</summary>
        private LocalFeed ResolveLocalFeed(string projectDir, NuGetSearchService search)
        {
            IReadOnlyList<NuGetSourceDefinition> sources = _sources.LoadSolutionSources(projectDir);

            if (search == null || !search.IsLocal || string.IsNullOrWhiteSpace(search.SourceUrl))
                return null;

            // Выбранный источник — приоритетный: берём его ключ из конфига, если URL совпадает.
            foreach (NuGetSourceDefinition source in sources)
            {
                if (source == null || source.IsRemote || string.IsNullOrWhiteSpace(source.Url))
                    continue;

                string sourceBaseDir = Path.GetDirectoryName(source.SourceConfigPath);
                if (UrlsMatch(search.SourceUrl, source.Url, projectDir, sourceBaseDir))
                {
                    return new LocalFeed
                    {
                        Path = NormalizePath(source.Url, sourceBaseDir),
                        SourceKey = source.Name
                    };
                }
            }

            // Источник живёт только в per-project хранилище студии — ключа в NuGet.Config нет.
            return new LocalFeed { Path = NormalizePath(search.SourceUrl, projectDir), SourceKey = null };
        }

        private static bool UrlsMatch(string selected, string candidate, string projectDir, string candidateBaseDir)
        {
            if (string.IsNullOrWhiteSpace(selected) || string.IsNullOrWhiteSpace(candidate))
                return false;

            string candidatePath = NormalizePath(candidate, candidateBaseDir);
            if (candidatePath == null)
                return false;

            return string.Equals(NormalizePath(selected, candidateBaseDir), candidatePath, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(NormalizePath(selected, projectDir), candidatePath, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizePath(string url, string baseDir)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            if (Path.IsPathRooted(url))
                return Path.GetFullPath(url);

            string root = string.IsNullOrWhiteSpace(baseDir) ? Directory.GetCurrentDirectory() : baseDir;
            return Path.GetFullPath(Path.Combine(root, url));
        }

        private sealed class LocalFeed
        {
            public string Path;
            public string SourceKey;
        }

        /// <summary>
        /// Подбирает конкретную версию зависимости: наименьшую стабильную, удовлетворяющую диапазону
        /// (как делает NuGet restore по умолчанию). Без источника версии не перечислить — <c>null</c>,
        /// и зависимость остаётся на msbuild restore.
        /// </summary>
        private static async Task<string> ResolveDependencyVersionAsync(NuGetPackageDependency dependency, NuGetSearchService search)
        {
            if (search == null)
                return null;

            IReadOnlyList<string> available = await search.GetVersionsAsync(dependency.Id, includePrerelease: true).ConfigureAwait(false);
            VersionRange range = ParseVersionRange(dependency.VersionRange);
            bool allowPrerelease = range?.MinVersion?.IsPrerelease == true;

            return available
                .Select(version => NuGetVersion.TryParse(version, out NuGetVersion parsed) ? parsed : null)
                .Where(version => version != null)
                .Where(version => !version.IsPrerelease || allowPrerelease)
                .Where(version => range == null || range.Satisfies(version))
                .OrderBy(version => version)
                .Select(version => version.ToNormalizedString())
                .FirstOrDefault();
        }

        private static VersionRange ParseVersionRange(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            return VersionRange.TryParse(text, out VersionRange range) ? range : null;
        }


        /// <summary>Убирает пакет из проекта (папку <c>packages\{id}.{version}</c> не трогаем — как NuGet).</summary>
        public void Uninstall(NuGetProjectPackages project, string id)
        {
            if (project == null)
                throw new ArgumentNullException(nameof(project));

            NuGetProjectConfig.Remove(project, id);
            NuGetProjectConfig.Save(project);
        }

        /// <summary>Каталог <c>packages</c> рядом с проектом — раскладка legacy <c>packages.config</c>.</summary>
        public static string GetPackagesFolder(NuGetProjectPackages project)
        {
            string projectDir = Path.GetDirectoryName(project?.ProjectPath) ?? string.Empty;
            return Path.Combine(projectDir, "packages");
        }

        /// <summary>
        /// Выполняет <c>msbuild -t:restore</c> для проекта. <c>null</c> — успех, иначе текст ошибки
        /// (в т.ч. «MSBuild не найден»): панель показывает его в строке состояния.
        /// </summary>
        public Task<string> RestoreAsync(string projectPath)
        {
            return Task.Run(() =>
            {
                string msbuild = FindMsBuild();
                if (string.IsNullOrWhiteSpace(msbuild))
                {
                    return "MSBuild not found: restore skipped. Build the project from Visual Studio.";
                }

                try
                {
                    NuGetLog.Info("Restore: msbuild -t:restore \"" + projectPath + "\"");
                    var info = new ProcessStartInfo(msbuild, "-t:restore -nologo -v:m \"" + projectPath + "\"")
                    {
                        WorkingDirectory = Path.GetDirectoryName(projectPath) ?? string.Empty,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8,
                        RedirectStandardError = true
                    };

                    using (Process process = Process.Start(info))
                    {
                        if (process == null)
                            return "Restore failed: process could not be started.";

                        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                        if (!process.WaitForExit(RestoreTimeoutMilliseconds))
                        {
                            try
                            {
                                process.Kill();
                            }
                            catch (Exception)
                            {
                                // Процесс уже завершился.
                            }

                            return "Restore timed out.";
                        }

                        return process.ExitCode == 0
                            ? null
                            : "Restore failed (exit " + process.ExitCode + "): " + FirstMeaningfulLine(output);
                    }
                }
                catch (Exception ex)
                {
                    return "Restore failed: " + ex.Message;
                }
            });
        }

        /// <summary>
        /// Ищет MSBuild: переменная <c>MSBUILD_EXE_PATH</c> (её выставляет хост, если уже запускал сборку),
        /// затем vswhere, затем <c>msbuild.exe</c> из PATH.
        /// </summary>
        public static string FindMsBuild()
        {
            string fromEnvironment = Environment.GetEnvironmentVariable("MSBUILD_EXE_PATH");
            if (!string.IsNullOrWhiteSpace(fromEnvironment) && File.Exists(fromEnvironment))
                return fromEnvironment;

            string vswhere = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Visual Studio",
                "Installer",
                "vswhere.exe");

            if (File.Exists(vswhere))
            {
                string found = RunAndRead(vswhere,
                    "-latest -prerelease -requires Microsoft.Component.MSBuild -find MSBuild\\**\\Bin\\MSBuild.exe");
                if (!string.IsNullOrWhiteSpace(found) && File.Exists(found))
                    return found;
            }

            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(directory))
                    continue;

                string candidate = Path.Combine(directory.Trim(), "msbuild.exe");
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        private static string RunAndRead(string fileName, string arguments)
        {
            try
            {
                var info = new ProcessStartInfo(fileName, arguments)
                {
                    UseShellExecute = false,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using (Process process = Process.Start(info))
                {
                    if (process == null)
                        return null;

                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(10000);
                    return output?.Trim();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string FirstMeaningfulLine(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
                return string.Empty;

            foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                if (trimmed.Length > 0 && trimmed.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                    return trimmed;
            }

            string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return lines.Length > 0 ? lines[lines.Length - 1].Trim() : string.Empty;
        }
    }
}
