using System;
using System.Diagnostics;
using System.IO;
using RPA.Logging;

namespace RPA.Core.Services
{
    /// <summary>Результат попытки открыть файл журнала из меню «Инструменты → Открыть лог».</summary>
    internal enum LogOpenResult
    {
        /// <summary>Файл передан приложению, назначенному в ОС для этого типа файлов.</summary>
        Opened,

        /// <summary>Файла журнала ещё нет (студия ничего не писала или файл удалён).</summary>
        FileMissing,

        /// <summary>ОС не смогла открыть файл (нет ассоциации, нет прав и т.п.).</summary>
        Failed
    }

    /// <summary>
    /// Открытие файла журнала студии (<c>log.txt</c>) приложением, назначенным в ОС для <c>.txt</c>.
    /// <para>
    /// Путь берётся у <see cref="Log.ResolveLogFilePath"/> — это тот же файл, в который пишет студия:
    /// относительный <c>log.txt</c> разрешается от папки приложения, как и у NLog (<c>${basedir}/log.txt</c>).
    /// </para>
    /// </summary>
    internal static class LogFileLauncher
    {
        /// <summary>
        /// Запуск файла приложением ОС. Шов для тестов: подменяется, чтобы не поднимать
        /// реальный процесс и ассоциацию файлов на машине сборки.
        /// </summary>
        internal static Action<string> ShellStart = StartWithOsAssociation;

        /// <summary>Полный путь открываемого журнала.</summary>
        internal static string ResolveLogFilePath()
        {
            return Log.ResolveLogFilePath();
        }

        /// <summary>
        /// Открывает журнал студии. Метод не бросает исключений: результат возвращается значением,
        /// а исключение оболочки — через <paramref name="error"/> (показывается окном ошибки студии).
        /// </summary>
        internal static LogOpenResult Open(out string logFilePath, out Exception error)
        {
            error = null;
            logFilePath = ResolveLogFilePath();

            if (!File.Exists(logFilePath))
            {
                return LogOpenResult.FileMissing;
            }

            try
            {
                ShellStart(logFilePath);
                return LogOpenResult.Opened;
            }
            catch (Exception ex)
            {
                error = ex;
                Log.Write($"Не удалось открыть файл журнала «{logFilePath}»: {ex}");
                return LogOpenResult.Failed;
            }
        }

        /// <summary>
        /// <c>UseShellExecute = true</c> — файл открывает приложение, назначенное в ОС для <c>.txt</c>
        /// (Блокнот, Notepad++, VS Code — что выбрано у пользователя), а не зашитый путь.
        /// </summary>
        private static void StartWithOsAssociation(string path)
        {
            _ = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
    }
}
