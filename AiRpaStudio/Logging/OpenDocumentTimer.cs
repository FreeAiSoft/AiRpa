using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace RPA.Logging
{
    /// <summary>
    /// Диагностика времени открытия документа (WF-дизайнер или редактор кода/XAML). Пишет
    /// контрольные точки в log.txt (через <see cref="Log.Write"/>) с дельтой от предыдущей точки
    /// и суммарным временем от начала текущего открытия документа. Не влияет на логику открытия —
    /// только замеры и логгирование.
    /// <para>
    /// Каждая метка дополнительно уходит в панель «Log» через подключаемый приёмник
    /// (<see cref="Attach"/>). Как и у <see cref="StartupTimer"/>, метки, пришедшие до подключения
    /// панели, накапливаются в буфере и сливаются в приёмник при подключении.
    /// </para>
    /// </summary>
    internal static class OpenDocumentTimer
    {
        private static readonly object Gate = new object();
        private static readonly List<string> Pending = new List<string>();
        private static Action<string> _sink;
        private static Stopwatch _total;
        private static long _lastMs;

        /// <summary>
        /// Начинает новый замер открытия документа и, если задан <paramref name="step"/>, фиксирует
        /// первую контрольную точку.
        /// </summary>
        public static void Begin(string step = null)
        {
            lock (Gate)
            {
                _total = Stopwatch.StartNew();
                _lastMs = 0;
            }

            if (!string.IsNullOrWhiteSpace(step))
            {
                Mark(step);
            }
        }

        /// <summary>
        /// Логирует контрольную точку открытия: сколько миллисекунд прошло от предыдущей точки
        /// и сколько всего от начала текущего открытия документа.
        /// </summary>
        public static void Mark(string step)
        {
            long total;
            long delta;

            lock (Gate)
            {
                if (_total == null)
                {
                    _total = Stopwatch.StartNew();
                    _lastMs = 0;
                }

                total = _total.ElapsedMilliseconds;
                delta = total - _lastMs;
                _lastMs = total;
            }

            string line = $"[OpenDocument] {step}: +{delta} ms (total {total} ms)";

            Log.Write(line);
            Forward(line);
        }

        /// <summary>
        /// Подключает приёмник строки (панель «Log») и сливает в него метки, накопленные до
        /// подключения, в порядке поступления.
        /// </summary>
        public static void Attach(Action<string> sink)
        {
            if (sink == null)
            {
                return;
            }

            List<string> buffered;
            lock (Gate)
            {
                _sink = sink;
                buffered = new List<string>(Pending);
                Pending.Clear();
            }

            foreach (string line in buffered)
            {
                sink(line);
            }
        }

        /// <summary>Отключает приёмник и очищает буфер (тестовый шов).</summary>
        internal static void ResetForTests()
        {
            lock (Gate)
            {
                _sink = null;
                Pending.Clear();
                _total = null;
                _lastMs = 0;
            }
        }

        private static void Forward(string line)
        {
            Action<string> sink;
            lock (Gate)
            {
                if (_sink == null)
                {
                    Pending.Add(line);
                    return;
                }

                sink = _sink;
            }

            sink(line);
        }
    }
}