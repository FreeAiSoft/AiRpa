using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace BuildExternalActivity
{
    /// <summary>
    /// Точка входа <c>BuildExternalActivity.exe</c>.
    /// <para>
    /// Собирает тестовую внешнюю активность <c>Activities.ExternalActivitiyTest</c> и её
    /// транзитивные зависимости (<c>ExternalTestCalc</c> + четыре листа-операции), а также
    /// базовую библиотеку <c>ActivityLibraryBase</c>, и упаковывает каждый проект в отдельный
    /// <c>.nupkg</c>. Внешняя активность не входит в <c>AiRpa.sln</c>, поэтому инструмент
    /// собирает и пакует её отдельно, вызывая MSBuild и nuget.exe как внешние процессы.
    /// Никакого UI и ожидания ввода.
    /// </para>
    /// </summary>
    internal static class Program
    {
        /// <summary>Версия пакета <c>ActivityLibraryBase</c>, которую ждёт <c>RPA-2\packages.config</c>.</summary>
        private const string ActivityLibraryBasePackageVersion = "1.0.0.82";

        /// <summary>Проект <c>ActivityLibraryBase</c>, который собирается и пакуется вместе с внешней активностью.</summary>
        private const string ActivityLibraryBaseProject = "ActivityLibraryBase\\ActivityLibraryBase.csproj";

        /// <summary>Пакеты, которые пакуются после сборки (в порядке зависимостей).</summary>
        /// <remarks>
        /// У <c>ActivityLibraryBase</c> версия задаётся явно (<see cref="ActivityLibraryBasePackageVersion"/>),
        /// чтобы <c>RPA-2</c> восстановил ровно ту версию, что прописана в его <c>packages.config</c>.
        /// Остальные пакеты берут версию из своих <c>.nuspec</c>.
        /// </remarks>
        private static readonly PackablePackage[] PackableNuspecs =
        {
            new PackablePackage("Activities.ExternalActivitiyTest\\Dependencies\\ExternalTestAdd\\ExternalTestAdd.nuspec"),
            new PackablePackage("Activities.ExternalActivitiyTest\\Dependencies\\ExternalTestSubtract\\ExternalTestSubtract.nuspec"),
            new PackablePackage("Activities.ExternalActivitiyTest\\Dependencies\\ExternalTestMultiply\\ExternalTestMultiply.nuspec"),
            new PackablePackage("Activities.ExternalActivitiyTest\\Dependencies\\ExternalTestDivide\\ExternalTestDivide.nuspec"),
            new PackablePackage("Activities.ExternalActivitiyTest\\Dependencies\\ExternalTestCalc\\ExternalTestCalc.nuspec"),
            new PackablePackage("Activities.ExternalActivitiyTest\\Activities.ExternalActivitiyTest.nuspec"),
            new PackablePackage("ActivityLibraryBase\\ActivityLibraryBase.nuspec", ActivityLibraryBasePackageVersion)
        };

        /// <summary>Один упаковываемый пакет: путь к <c>.nuspec</c> и необязательная явная версия.</summary>
        private sealed class PackablePackage
        {
            public PackablePackage(string nuspec, string version = null)
            {
                Nuspec = nuspec;
                Version = version;
            }

            /// <summary>Относительный путь к <c>.nuspec</c> от корня репозитория.</summary>
            public string Nuspec { get; }

            /// <summary>Явная версия пакета; <c>null</c> — версия из <c>.nuspec</c>.</summary>
            public string Version { get; }
        }

        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch (Exception) { }

            if (!BuildOptions.TryParse(args, out BuildOptions options, out string error))
            {
                Console.Error.WriteLine("Ошибка аргументов: " + error);
                Console.Error.WriteLine();
                Console.Error.WriteLine(Usage);

                return (int)BuildExitCode.BadArguments;
            }

            if (options.ShowHelp)
            {
                Console.WriteLine(Usage);

                return (int)BuildExitCode.Success;
            }

            try
            {
                string repositoryRoot = ResolveRepositoryRoot();

                if (string.IsNullOrEmpty(repositoryRoot))
                {
                    Console.Error.WriteLine("Не найден корень репозитория (AiRpa.sln).");

                    return (int)BuildExitCode.ProjectNotFound;
                }

                string projectPath = options.ProjectPath ?? ResolveDefaultProject(repositoryRoot);

                if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
                {
                    Console.Error.WriteLine("Проект не найден: " + projectPath);

                    return (int)BuildExitCode.ProjectNotFound;
                }

                string msbuild = FindMsBuild();

                if (msbuild == null)
                {
                    Console.Error.WriteLine("MSBuild не найден. Установите Visual Studio (MSBuild) или укажите его в PATH.");

                    return (int)BuildExitCode.MsBuildNotFound;
                }

                string nuget = FindNuGet(repositoryRoot);

                if (nuget == null)
                {
                    Console.Error.WriteLine("nuget.exe не найден (ни в корне репозитория, ни в PATH).");

                    return (int)BuildExitCode.NuGetNotFound;
                }

                string outDir = ResolveOutputDirectory(options.OutputPath, repositoryRoot);

                Console.WriteLine("Сборка проектов: внешняя активность «" + projectPath + "» и «" + ActivityLibraryBaseProject + "» (конфигурация " + options.Configuration + ").");
                Console.WriteLine("MSBuild: " + msbuild);
                Console.WriteLine();

                foreach (string project in new[] { projectPath, Path.Combine(repositoryRoot, ActivityLibraryBaseProject) })
                {
                    int buildExit = BuildProject(msbuild, project, options.Configuration);

                    if (buildExit != 0)
                    {
                        Console.Error.WriteLine("Сборка не удалась: " + project + " (код " + buildExit + ").");

                        return (int)BuildExitCode.BuildFailed;
                    }
                }

                Directory.CreateDirectory(outDir);
                Console.WriteLine();
                Console.WriteLine("Упаковка в NuGet-пакеты: «" + outDir + "».");
                Console.WriteLine("nuget: " + nuget);
                Console.WriteLine();

                foreach (PackablePackage package in PackableNuspecs)
                {
                    string nuspec = Path.Combine(repositoryRoot, package.Nuspec);

                    if (!File.Exists(nuspec))
                    {
                        Console.Error.WriteLine("Нет файла .nuspec: " + nuspec);

                        return (int)BuildExitCode.PackFailed;
                    }

                    string packArgs = "pack " + Quote(nuspec)
                        + " -Properties Configuration=" + options.Configuration
                        + " -OutputDirectory " + Quote(outDir)
                        + " -NonInteractive";

                    if (!string.IsNullOrWhiteSpace(package.Version))
                    {
                        packArgs += " -Version " + package.Version;
                    }

                    int packExit = Run(nuget, packArgs, out string packOutput);
                    Console.WriteLine(packOutput);

                    if (packExit != 0)
                    {
                        Console.Error.WriteLine("Упаковка не удалась: " + package.Nuspec + " (код " + packExit + ").");

                        return (int)BuildExitCode.PackFailed;
                    }
                }

                Console.WriteLine();
                Console.WriteLine("Готово. Пакеты лежат в «" + outDir + "».");

                return (int)BuildExitCode.Success;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Инструмент упал: " + ex);

                return (int)BuildExitCode.Faulted;
            }
        }

        /// <summary>Запускает процесс и возвращает код возврата вместе с объединённым stdout+stderr.</summary>
        private static int Run(string fileName, string arguments, out string output)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using (Process process = Process.Start(psi))
            {
                System.Threading.Tasks.Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                System.Threading.Tasks.Task<string> stderr = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                output = stdout.Result + stderr.Result;

                return process.ExitCode;
            }
        }

        /// <summary>Собирает один проект MSBuild и выводит его stdout+stderr в консоль.</summary>
        private static int BuildProject(string msbuild, string projectPath, string configuration)
        {
            string buildArgs = Quote(projectPath)
                + " /nologo /m /v:minimal"
                + " /p:Configuration=" + configuration;

            int exit = Run(msbuild, buildArgs, out string output);
            Console.WriteLine(output);

            return exit;
        }

        /// <summary>Ищет MSBuild.exe через vswhere, затем по PATH.</summary>
        private static string FindMsBuild()
        {
            string vswhere = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Visual Studio", "Installer", "vswhere.exe");

            if (File.Exists(vswhere))
            {
                string candidate = RunAndGetFirstLine(
                    vswhere,
                    "-latest -requires Microsoft.Component.MSBuild -find MSBuild\\**\\Bin\\MSBuild.exe");

                if (candidate != null)
                {
                    return candidate;
                }
            }

            return FindOnPath("MSBuild.exe");
        }

        /// <summary>Запускает команду и возвращает первую непустую строку-файл из её stdout.</summary>
        private static string RunAndGetFirstLine(string fileName, string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using (Process process = Process.Start(psi))
                {
                    string stdout = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();

                    foreach (string line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string candidate = line.Trim();

                        if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Поиск не должен ронять сборку: пробуем следующий способ.
            }

            return null;
        }

        /// <summary>Ищет nuget.exe в корне репозитория, затем в PATH.</summary>
        private static string FindNuGet(string repositoryRoot)
        {
            string local = Path.Combine(repositoryRoot, "nuget.exe");

            if (File.Exists(local))
            {
                return local;
            }

            return FindOnPath("nuget.exe");
        }

        /// <summary>Ищет исполняемый файл в каталогах PATH.</summary>
        private static string FindOnPath(string fileName)
        {
            string path = Environment.GetEnvironmentVariable("PATH");

            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            foreach (string directory in path.Split(';'))
            {
                string candidate = Path.Combine(directory.Trim(), fileName);

                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>Поднимается от каталога exe вверх до каталога с <c>AiRpa.sln</c>.</summary>
        private static string ResolveRepositoryRoot()
        {
            string directory = AppDomain.CurrentDomain.BaseDirectory;

            while (!string.IsNullOrEmpty(directory) && !File.Exists(Path.Combine(directory, "AiRpa.sln")))
            {
                directory = Path.GetDirectoryName(directory);
            }

            return directory;
        }

        /// <summary>Преобразует <paramref name="outputPath"/> в абсолютный каталог вывода.</summary>
        /// <remarks>
        /// Относительный <c>--out</c> считается от каталога проекта инструмента
        /// (<c>tools\BuildExternalActivity</c>), а не от текущего рабочего каталога. Visual Studio
        /// запускает проект из <c>bin\Debug\net472</c>, поэтому ранее <c>..\..\nuget_local</c>
        /// попадал в <c>bin\nuget_local</c>, а не в корень репозитория.
        /// </remarks>
        private static string ResolveOutputDirectory(string outputPath, string repositoryRoot)
        {
            if (Path.IsPathRooted(outputPath))
            {
                return Path.GetFullPath(outputPath).TrimEnd('\\', '/');
            }

            string toolDirectory = Path.Combine(repositoryRoot, "tools", "BuildExternalActivity");

            return Path.GetFullPath(Path.Combine(toolDirectory, outputPath)).TrimEnd('\\', '/');
        }


        /// <summary>Корневой csproj активности по умолчанию.</summary>
        private static string ResolveDefaultProject(string repositoryRoot)
        {
            return Path.Combine(repositoryRoot, "Activities.ExternalActivitiyTest", "Activities.ExternalActivitiyTest.csproj");
        }

        private static string Quote(string value)
        {
            // Обратный слэш перед закрывающей кавычкой экранировал бы её при разборе командной
            // строки, поэтому удваиваем trailing backslash.
            if (value.EndsWith("\\", StringComparison.Ordinal))
            {
                value += "\\";
            }

            return "\"" + value + "\"";
        }

        private const string Usage =
@"BuildExternalActivity — сборка и упаковка тестовой внешней активности, её транзитивных зависимостей и библиотеки ActivityLibraryBase.

Использование:
  BuildExternalActivity --out <папка> [--project <csproj>] [--configuration Release|Debug]

Параметры:
  --out            Куда положить собранные .nupkg пакеты (обязательно).
  --project        Корневой csproj активности (по умолчанию Activities.ExternalActivitiyTest\Activities.ExternalActivitiyTest.csproj).
  --configuration  Конфигурация сборки: Release (по умолчанию) или Debug.
  --help           Показать справку.

Собираются и пакуются:
  ExternalTestAdd, ExternalTestSubtract, ExternalTestMultiply, ExternalTestDivide,
  ExternalTestCalc, Activities.ExternalActivitiyTest, ActivityLibraryBase (1.0.0.82).";
    }

    /// <summary>Коды возврата <c>BuildExternalActivity.exe</c>.</summary>
    internal enum BuildExitCode
    {
        /// <summary>Все проекты собраны и упакованы в указанную папку.</summary>
        Success = 0,

        /// <summary>MSBuild завершился с ошибкой.</summary>
        BuildFailed = 1,

        /// <summary>Неверные аргументы командной строки.</summary>
        BadArguments = 2,

        /// <summary>MSBuild.exe не найден.</summary>
        MsBuildNotFound = 3,

        /// <summary>Корневой csproj активности не найден.</summary>
        ProjectNotFound = 4,

        /// <summary>nuget.exe не найден.</summary>
        NuGetNotFound = 5,

        /// <summary>Упаковка одного из проектов не удалась.</summary>
        PackFailed = 6,

        /// <summary>Непредвиденная ошибка инструмента.</summary>
        Faulted = 7
    }

    /// <summary>Разобранные параметры <c>BuildExternalActivity.exe</c>.</summary>
    internal sealed class BuildOptions
    {
        /// <summary>Куда положить собранные .nupkg пакеты.</summary>
        public string OutputPath { get; set; }

        /// <summary>Корневой csproj активности; пусто — путь по умолчанию.</summary>
        public string ProjectPath { get; set; }

        /// <summary>Конфигурация сборки (по умолчанию Release).</summary>
        public string Configuration { get; set; } = "Release";

        /// <summary>Показать справку и выйти успешно.</summary>
        public bool ShowHelp { get; set; }

        /// <summary>Разбирает командную строку; ошибки — это код 2 и справка, а не исключение.</summary>
        public static bool TryParse(IList<string> args, out BuildOptions options, out string error)
        {
            options = new BuildOptions();
            error = null;

            if (args == null || args.Count == 0)
            {
                error = "не указан параметр --out <папка>";
                return false;
            }

            for (int index = 0; index < args.Count; index++)
            {
                string name = (args[index] ?? string.Empty).Trim();

                switch (name.ToLowerInvariant())
                {
                    case "--help":
                    case "-h":
                    case "-?":
                    case "/?":
                        options.ShowHelp = true;
                        break;

                    case "--out":
                        if (!TakeValue(args, ref index, name, out string outDir, out error))
                        {
                            return false;
                        }

                        options.OutputPath = outDir;
                        break;

                    case "--project":
                        if (!TakeValue(args, ref index, name, out string project, out error))
                        {
                            return false;
                        }

                        options.ProjectPath = project;
                        break;

                    case "--configuration":
                    case "--config":
                        if (!TakeValue(args, ref index, name, out string configuration, out error))
                        {
                            return false;
                        }

                        string normalized = configuration.Trim();

                        if (!string.Equals(normalized, "Release", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(normalized, "Debug", StringComparison.OrdinalIgnoreCase))
                        {
                            error = "параметр «" + name + "» ждёт Release или Debug, получено «" + configuration + "»";
                            return false;
                        }

                        options.Configuration = normalized;
                        break;

                    default:
                        error = "неизвестный параметр «" + name + "»";
                        return false;
                }
            }

            if (options.ShowHelp)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(options.OutputPath))
            {
                error = "не указан параметр --out <папка>";
                return false;
            }

            return true;
        }

        private static bool TakeValue(IList<string> args, ref int index, string name, out string value, out string error)
        {
            value = null;
            error = null;

            if (index + 1 >= args.Count)
            {
                error = "параметр «" + name + "» ждёт значение";
                return false;
            }

            value = args[++index];

            if (string.IsNullOrWhiteSpace(value))
            {
                error = "параметр «" + name + "» ждёт непустое значение";
                return false;
            }

            return true;
        }
    }
}
