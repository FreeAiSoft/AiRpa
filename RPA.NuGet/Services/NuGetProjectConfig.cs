using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using RPA.NuGet.Models;

namespace RPA.NuGet.Services
{
    /// <summary>
    /// Reads and writes the NuGet package references of a project.
    /// Supports legacy <c>packages.config</c> projects and SDK-style
    /// <c>PackageReference</c> projects.
    /// </summary>
    public static class NuGetProjectConfig
    {
        public static NuGetProjectPackages Load(string projectPath)
        {
            if (string.IsNullOrWhiteSpace(projectPath))
                throw new ArgumentException("Project path is required.", nameof(projectPath));

            string fullPath = Path.GetFullPath(projectPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("Project file not found.", fullPath);

            bool isSdk = IsSdkStyle(fullPath);

            var project = new NuGetProjectPackages
            {
                ProjectPath = fullPath,
                IsSdkStyle = isSdk,
                TargetFramework = DetermineTargetFramework(fullPath)
            };

            if (isSdk)
            {
                XDocument document = XDocument.Load(fullPath);
                foreach (XElement packageRef in document.Root.Descendants()
                    .Where(e => e.Name.LocalName == "PackageReference"))
                {
                    string id = (string)packageRef.Attribute("Include");
                    if (string.IsNullOrWhiteSpace(id))
                        continue;

                    project.Packages.Add(new NuGetPackageReference
                    {
                        Id = id,
                        Version = (string)packageRef.Attribute("Version")
                    });
                }
            }
            else
            {
                project.PackagesConfigPath = GetPackagesConfigPath(fullPath);
                if (File.Exists(project.PackagesConfigPath))
                {
                    XDocument document = XDocument.Load(project.PackagesConfigPath);
                    foreach (XElement package in document.Root.Elements().Where(e => e.Name.LocalName == "package"))
                    {
                        string id = (string)package.Attribute("id");
                        if (string.IsNullOrWhiteSpace(id))
                            continue;

                        project.Packages.Add(new NuGetPackageReference
                        {
                            Id = id,
                            Version = (string)package.Attribute("version"),
                            TargetFramework = (string)package.Attribute("targetFramework")
                        });
                    }
                }
            }

            return project;
        }

        public static void Save(NuGetProjectPackages project)
        {
            if (project == null)
                throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(project.ProjectPath))
                throw new InvalidOperationException("Project path is not set.");

            if (project.IsSdkStyle)
                SaveSdkStyle(project);
            else
                SavePackagesConfig(project);
        }

        public static void Add(NuGetProjectPackages project, string id, string version)
        {
            if (project == null)
                throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Package id is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(version))
                throw new ArgumentException("Package version is required.", nameof(version));

            var existing = Find(project, id);
            if (existing != null)
            {
                existing.Version = version;
                return;
            }

            project.Packages.Add(new NuGetPackageReference { Id = id, Version = version });
        }

        public static void Remove(NuGetProjectPackages project, string id)
        {
            if (project == null)
                throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Package id is required.", nameof(id));

            project.Packages.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public static void Update(NuGetProjectPackages project, string id, string version)
        {
            if (project == null)
                throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(version))
                throw new ArgumentException("Package version is required.", nameof(version));

            var existing = Find(project, id);
            if (existing != null)
            {
                existing.Version = version;
                return;
            }

            project.Packages.Add(new NuGetPackageReference { Id = id, Version = version });
        }

        public static NuGetPackageReference Find(NuGetProjectPackages project, string id)
        {
            if (project == null)
                return null;

            return project.Packages.FirstOrDefault(
                p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public static bool Contains(NuGetProjectPackages project, string id)
        {
            return Find(project, id) != null;
        }

        public static bool IsSdkStyle(string projectPath)
        {
            XDocument document = XDocument.Load(projectPath);
            XElement root = document.Root;
            return root != null
                   && string.Equals(root.Name.LocalName, "Project", StringComparison.OrdinalIgnoreCase)
                   && root.Attribute("Sdk") != null;
        }

        public static string GetPackagesConfigPath(string projectPath)
        {
            return Path.Combine(Path.GetDirectoryName(projectPath) ?? string.Empty, "packages.config");
        }

        /// <summary>
        /// Определяет целевой фреймворк проекта из <c>.csproj</c>: SDK-style
        /// <c>TargetFramework</c>/<c>TargetFrameworks</c> (берётся первый) или legacy
        /// <c>TargetFrameworkVersion</c> (<c>v4.7.2</c> → <c>net472</c>). <c>null</c>, если
        /// определить не удалось.
        /// </summary>
        public static string DetermineTargetFramework(string projectPath)
        {
            if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
                return null;

            XDocument document = XDocument.Load(projectPath);
            XElement root = document.Root;
            if (root == null)
                return null;

            XElement targetFramework = root.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "TargetFramework");
            if (targetFramework != null)
            {
                string value = FirstTfm(targetFramework.Value);
                if (value != null)
                    return value;
            }

            XElement targetFrameworks = root.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "TargetFrameworks");
            if (targetFrameworks != null)
            {
                string value = FirstTfm(targetFrameworks.Value);
                if (value != null)
                    return value;
            }

            XElement targetFrameworkVersion = root.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "TargetFrameworkVersion");
            return targetFrameworkVersion == null ? null : NormalizeTargetFramework(targetFrameworkVersion.Value);
        }

        /// <summary>Первый TFM из списка, разделённого <c>;</c> (multi-targeting).</summary>
        private static string FirstTfm(string raw)
        {
            string[] parts = (raw ?? string.Empty).Split(';');
            return parts.Length == 0 ? null : NormalizeTargetFramework(parts[0]);
        }

        /// <summary>Нормализует TFM: <c>v4.7.2</c> → <c>net472</c>, <c>net48</c> → <c>net48</c>.</summary>
        private static string NormalizeTargetFramework(string raw)
        {
            string value = (raw ?? string.Empty).Trim();
            if (value.Length == 0)
                return null;

            if (value.StartsWith("net", StringComparison.OrdinalIgnoreCase))
                return value.ToLowerInvariant();

            if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(1);

            // 4.7.2 → net472, 4.8 → net48, 5.0 → net5.0
            if (value.All(c => char.IsDigit(c) || c == '.'))
                return "net" + value.Replace(".", string.Empty);

            return value.ToLowerInvariant();
        }


        private static void SaveSdkStyle(NuGetProjectPackages project)
        {
            XDocument document = XDocument.Load(project.ProjectPath, LoadOptions.PreserveWhitespace);
            XElement root = document.Root;
            if (root == null)
                throw new InvalidDataException("Project file is empty.");

            var wanted = new HashSet<string>(project.Packages.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);

            List<XElement> packageRefs = root.Descendants()
                .Where(e => e.Name.LocalName == "PackageReference")
                .ToList();

            foreach (XElement packageRef in packageRefs)
            {
                string id = (string)packageRef.Attribute("Include");
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                if (wanted.Contains(id))
                {
                    var target = Find(project, id);
                    packageRef.SetAttributeValue("Version", target?.Version);
                    wanted.Remove(id);
                }
                else
                {
                    packageRef.Remove();
                }
            }

            var newRefs = project.Packages
                .Where(p => wanted.Contains(p.Id))
                .OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (newRefs.Count > 0)
            {
                XElement itemGroup = root.Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "ItemGroup"
                                         && e.Elements().Any(x => x.Name.LocalName == "PackageReference"));

                if (itemGroup == null)
                {
                    itemGroup = new XElement("ItemGroup");
                    root.Add(itemGroup);
                }

                foreach (var package in newRefs)
                {
                    itemGroup.Add(new XElement("PackageReference",
                        new XAttribute("Include", package.Id),
                        new XAttribute("Version", package.Version ?? string.Empty)));
                }
            }

            document.Save(project.ProjectPath);
        }

        private static void SavePackagesConfig(NuGetProjectPackages project)
        {
            string configPath = project.PackagesConfigPath ?? GetPackagesConfigPath(project.ProjectPath);
            project.PackagesConfigPath = configPath;

            XDocument document;
            XElement packages;
            if (File.Exists(configPath))
            {
                document = XDocument.Load(configPath, LoadOptions.PreserveWhitespace);
                packages = document.Root;
                if (packages == null || packages.Name.LocalName != "packages")
                    throw new InvalidDataException("Invalid packages.config: root <packages> element missing.");

                packages.Elements().Where(e => e.Name.LocalName == "package").Remove();
            }
            else
            {
                document = new XDocument();
                packages = new XElement("packages");
                document.Add(packages);
            }

            string defaultTargetFramework = project.Packages
                .Where(p => !string.IsNullOrWhiteSpace(p.TargetFramework))
                .Select(p => p.TargetFramework)
                .FirstOrDefault() ?? project.TargetFramework ?? "net472";

            foreach (var package in project.Packages.OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase))
            {
                packages.Add(new XElement("package",
                    new XAttribute("id", package.Id),
                    new XAttribute("version", package.Version ?? string.Empty),
                    new XAttribute("targetFramework", string.IsNullOrWhiteSpace(package.TargetFramework)
                        ? defaultTargetFramework
                        : package.TargetFramework)));
            }

            document.Save(configPath);

            SyncLegacyProjectReferences(project);
        }

        /// <summary>
        /// Синхронизирует <c>&lt;Reference&gt;</c> в legacy-проекте с содержимым <c>packages.config</c>.
        /// Для каждого пакета, распакованного в локальную папку <c>packages\</c>, добавляет ссылку с
        /// <c>HintPath</c> на каждый DLL из <c>lib\&lt;tfm&gt;</c>. Без этой ссылки XAML-компилятор и
        /// дизайнер Visual Studio не могут разрешить внешние активности пакета и выдают
        /// <c>XC1027</c> («Could not find type ... in assembly ...»).
        /// </summary>
        private static void SyncLegacyProjectReferences(NuGetProjectPackages project)
        {
            if (project == null || string.IsNullOrWhiteSpace(project.ProjectPath) || !File.Exists(project.ProjectPath))
                return;

            string projectDir = Path.GetDirectoryName(project.ProjectPath) ?? string.Empty;

            XDocument document;
            try
            {
                document = XDocument.Load(project.ProjectPath, LoadOptions.PreserveWhitespace);
            }
            catch (Exception)
            {
                // Ошибка чтения csproj не должна ломать установку пакета.
                return;
            }

            XElement root = document.Root;
            if (root == null)
                return;

            // 1. Убираем существующие ссылки на локальную папку packages\ — ею владеет packages.config.
            //    Системные ссылки (без HintPath) и ссылки на другие каталоги (например, ..\packages)
            //    не трогаем.
            foreach (XElement reference in root.Descendants().Where(e => e.Name.LocalName == "Reference").ToList())
            {
                XElement hintPath = reference.Elements().FirstOrDefault(e => e.Name.LocalName == "HintPath");
                if (hintPath != null && IsProjectLocalPackagesPath((string)hintPath))
                    reference.Remove();
            }

            // 2. Собираем новые ссылки для всех пакетов проекта.
            var newReferences = new List<XElement>();
            foreach (NuGetPackageReference package in project.Packages)
            {
                foreach (PackageAssemblyFile assembly in EnumeratePackageAssemblies(projectDir, project, package))
                {
                    newReferences.Add(new XElement(root.Name.Namespace + "Reference",
                        new XAttribute("Include", assembly.AssemblyName),
                        new XElement(root.Name.Namespace + "HintPath", assembly.HintPath)));
                }
            }

            // 3. Кладём в ItemGroup со Reference; если его нет — создаём перед первым ItemGroup с Compile.
            if (newReferences.Count > 0)
            {
                XElement referenceGroup = root.Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "ItemGroup"
                                         && e.Elements().Any(x => x.Name.LocalName == "Reference"));

                if (referenceGroup == null)
                {
                    referenceGroup = new XElement(root.Name.Namespace + "ItemGroup");
                    XElement firstCompileGroup = root.Descendants()
                        .FirstOrDefault(e => e.Name.LocalName == "ItemGroup"
                                             && e.Elements().Any(x => x.Name.LocalName == "Compile"));
                    if (firstCompileGroup != null)
                        firstCompileGroup.AddBeforeSelf(referenceGroup);
                    else
                        root.Add(referenceGroup);
                }

                foreach (XElement reference in newReferences)
                    referenceGroup.Add(reference);
            }

            document.Save(project.ProjectPath);
        }

        /// <summary>Ссылка указывает в локальную папку <c>packages\</c> рядом с проектом (не <c>..\packages</c>).</summary>
        private static bool IsProjectLocalPackagesPath(string hintPath)
        {
            if (string.IsNullOrWhiteSpace(hintPath))
                return false;

            return hintPath.Trim().Replace('/', '\\')
                .StartsWith("packages\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Перечисляет DLL распакованного пакета, для которых нужно прописать ссылку. Выбирает
        /// подпапку <c>lib\&lt;tfm&gt;</c>: точное совпадение с TFM проекта, иначе первую папку <c>net*</c>.
        /// Отсутствие распакованного пакета — не ошибка: ссылки просто не пишутся.
        /// </summary>
        private static IEnumerable<PackageAssemblyFile> EnumeratePackageAssemblies(
            string projectDir,
            NuGetProjectPackages project,
            NuGetPackageReference package)
        {
            if (package == null || string.IsNullOrWhiteSpace(package.Id) || string.IsNullOrWhiteSpace(package.Version))
                yield break;

            string libDir = Path.Combine(projectDir, "packages", package.Id + "." + package.Version, "lib");
            if (!Directory.Exists(libDir))
                yield break;

            string tfm = SelectLibTargetFramework(libDir, project?.TargetFramework);
            if (tfm == null)
                yield break;

            string tfmDir = Path.Combine(libDir, tfm);
            if (!Directory.Exists(tfmDir))
                yield break;

            foreach (string dll in Directory.GetFiles(tfmDir, "*.dll").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                yield return new PackageAssemblyFile
                {
                    AssemblyName = Path.GetFileNameWithoutExtension(dll),
                    HintPath = "packages\\" + package.Id + "." + package.Version + "\\lib\\" + tfm + "\\" + Path.GetFileName(dll)
                };
            }
        }

        private static string SelectLibTargetFramework(string libDir, string targetFramework)
        {
            string[] directories = Directory.GetDirectories(libDir)
                .Select(directory => Path.GetFileName(directory))
                .Where(name => name.StartsWith("net", StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (directories.Length == 0)
                return null;

            if (!string.IsNullOrWhiteSpace(targetFramework))
            {
                string exact = directories.FirstOrDefault(name =>
                    string.Equals(name, targetFramework, StringComparison.OrdinalIgnoreCase));
                if (exact != null)
                    return exact;
            }

            return directories[0];
        }

        private sealed class PackageAssemblyFile
        {
            public string AssemblyName;
            public string HintPath;
        }
    }
}


