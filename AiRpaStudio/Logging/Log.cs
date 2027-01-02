using System;
using System.IO;
using System.Windows.Threading;
using RPA.Helpers;

namespace RPA.Logging
{
    internal class Log
    {
        private static string log = "log.txt";

        /// <summary>Путь файла журнала. Переопределяется тестами, чтобы не писать в рабочий <c>log.txt</c>.</summary>
        internal static string LogFilePath
        {
            get => log;
            set => log = string.IsNullOrWhiteSpace(value) ? "log.txt" : value;
        }

        /// <summary>
        /// Полный путь файла журнала. Относительный путь (по умолчанию <c>log.txt</c>) разрешается
        /// от папки приложения — так же, как пишет NLog (<c>${basedir}/log.txt</c>), и не зависит от
        /// текущего каталога процесса, поэтому запись и открытие файла из меню «Инструменты → Открыть лог»
        /// всегда попадают в один и тот же файл.
        /// </summary>
        internal static string ResolveLogFilePath()
        {
            if (Path.IsPathRooted(log))
            {
                return log;
            }

            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, log);
        }

        /// <summary>Приёмник для панели «Log» студии: (уровень, сообщение). Подключается на UI-потоке.</summary>
        internal static Action<int, string> ControlSink;

        /// <summary>
        /// Пишет сообщение и в файл журнала, и в панель «Log» (если приёмник подключён).
        /// Используется для событий загрузки внешних активностей и их зависимостей.
        /// </summary>
        internal static void Loading(string message, int logLevel = (int)RpaCommon.Enums.LogLevel.Trace)
        {
            string level = ((RpaCommon.Enums.LogLevel)logLevel).ToString();
            Write($"[{level}] {message}");
            ControlSink?.Invoke(logLevel, message);
        }


        public static void Write(string logString, Exception exc = null)
        {
            string text = $"{string.Format("[{0:H:mm:ss:fff}] ", DateTime.Now)} {logString}\n";
            if (exc != null)
            {
                text += $"{exc}\n{exc.StackTrace}";
            }

            try
            {
                // Путь разрешается от папки приложения (ResolveLogFilePath): тот же файл открывает
                // пункт меню «Инструменты → Открыть лог», независимо от рабочего каталога процесса.
                using StreamWriter sw = File.AppendText(ResolveLogFilePath());
                sw.WriteLine(text);
                Console.WriteLine(text);
                sw.Close();
            }
            catch (Exception)
            {
                //Console.WriteLine($"Исключение при доступе к логу\n{ex}");
            }
        }

        /// <summary>
        /// Падение процесса (не UI-поток, например рабочий поток WF или MCP-сервер).
        /// Текст ошибки пишется в <c>log.txt</c> и показывается окном ошибки.
        /// </summary>
        public static void AppDomain_CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            ReportExceptionAndShowMessage(e.ExceptionObject as Exception);
            ShutdownApplication();
        }

        /// <summary>
        /// Падение UI-потока WPF. Раньше здесь стоял WinForms-обработчик
        /// (WinForms ThreadException), который для WPF-приложения
        /// не срабатывает: исключения диспетчера ловятся именно этим событием.
        /// </summary>
        public static void Application_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            ReportExceptionAndShowMessage(e.Exception);
            e.Handled = true;
            ShutdownApplication();
        }

        /// <summary>
        /// Логирует падение и показывает его окном ошибки студии (с версией, временем и стеком).
        /// </summary>
        public static void ReportExceptionAndShowMessage(Exception ex)
        {
            try
            {
                ReportException(ErrorDialog.FormatCrashMessage(ex));
            }
            catch (Exception)
            {
                // Лог не должен помешать показать саму ошибку.
            }

            ErrorDialog.ShowCrash(ex);
        }

        public static void ReportException(string text)
        {
            Write(text);
        }

        internal static void Write(Exception ex2)
        {
            throw new NotImplementedException();
        }

        private static void ShutdownApplication()
        {
            try
            {
                System.Windows.Application.Current?.Shutdown();
            }
            catch (Exception)
            {
                // Приложение уже завершается — повторный Shutdown не нужен.
            }
        }
    }
}
