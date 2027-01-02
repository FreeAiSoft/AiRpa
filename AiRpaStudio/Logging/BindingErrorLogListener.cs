using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace RPA.Logging
{
    /// <summary>
    /// Диагностика WPF-привязок: ошибки источника данных <c>System.Windows.Data</c>
    /// («BindingExpression path error», «Cannot find source», «property not found» и т.п.) WPF пишет
    /// только в окно вывода отладчика, поэтому в <c>log.txt</c> их не было и причина «условие триггера
    /// заглушки пустого дизайнера не сработало» по журналу не читалась (план
    /// <c>Designer_EmptyState_Fix_Plan.md</c>, раунд 2 — только логгирование).
    /// <para>
    /// Слушатель пишет сообщения в журнал студии с дедупликацией и ограничением: одна и та же ошибка
    /// привязки повторяется на каждой перерисовке, а журнал обязан остаться читаемым. Ничего, кроме
    /// записи в журнал, слушатель не делает.
    /// </para>
    /// </summary>
    internal sealed class BindingErrorLogListener : TraceListener
    {
        /// <summary>Сколько разных сообщений привязок попадёт в журнал за запуск студии.</summary>
        internal const int MaxMessages = 150;

        /// <summary>Префикс строк слушателя в журнале — по нему ищем ошибки привязок в <c>log.txt</c>.</summary>
        internal const string LogPrefix = "Binding: ";

        private readonly object _sync = new object();
        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        private readonly StringBuilder _pending = new StringBuilder();
        private int _written;
        private bool _limitReported;

        /// <summary>
        /// Подключает слушатель к источнику трассировки привязок WPF. Вызывается один раз на старте
        /// студии (<c>App</c>): каждый вызов добавляет свой слушатель, поэтому повторно не зовётся.
        /// </summary>
        internal static BindingErrorLogListener Install()
        {
            BindingErrorLogListener listener = null;

            try
            {
                // Refresh() перечитывает переключатели трассировки: без него уровень источника может
                // остаться Off и слушатель не получит ни одного сообщения.
                PresentationTraceSources.Refresh();
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

                listener = new BindingErrorLogListener();
                PresentationTraceSources.DataBindingSource.Listeners.Add(listener);

                Log.Write(LogPrefix + "слушатель ошибок WPF-привязок подключён (System.Windows.Data)");
            }
            catch (Exception ex)
            {
                // Диагностика не имеет права ронять студию.
                Log.Write(LogPrefix + "не удалось подключить слушатель ошибок привязок: " + ex.Message);
            }

            return listener;
        }

        /// <inheritdoc />
        public override void Write(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            lock (_sync)
            {
                _ = _pending.Append(message);
            }
        }

        /// <inheritdoc />
        public override void WriteLine(string message)
        {
            string text;

            lock (_sync)
            {
                _ = _pending.Append(message);
                text = _pending.ToString();
                _pending.Clear();
            }

            Record(text);
        }

        /// <summary>
        /// Пишет сообщение привязки в журнал студии: один раз на текст и не больше
        /// <see cref="MaxMessages"/> разных сообщений за запуск.
        /// </summary>
        internal void Record(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            // Сообщения привязок многострочные: в журнале одна запись обязана быть одной строкой.
            string text = message
                .Replace("\r\n", " | ")
                .Replace("\n", " | ")
                .Replace("\r", " | ")
                .Trim();

            lock (_sync)
            {
                if (!_seen.Add(text))
                {
                    return;
                }

                if (_written >= MaxMessages)
                {
                    if (!_limitReported)
                    {
                        _limitReported = true;
                        Log.Write(LogPrefix + $"лимит {MaxMessages} сообщений исчерпан — остальные ошибки WPF-привязок в журнал не пишутся");
                    }

                    return;
                }

                _written++;
            }

            try
            {
                Log.Write(LogPrefix + text);
            }
            catch (Exception)
            {
                // Журнал не должен ломать UI-поток, по которому идёт привязка.
            }
        }
    }
}
