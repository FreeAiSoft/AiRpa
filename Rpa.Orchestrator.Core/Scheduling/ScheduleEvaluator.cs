using System;
using System.Collections.Generic;

namespace Rpa.Orchestrator.Core.Scheduling
{
    /// <summary>Чистая функция расчёта следующего запуска и проверки правила повтора.</summary>
    public static class ScheduleEvaluator
    {
        public static DateTimeOffset? GetNextRunAt(ScheduleTrigger trigger, DateTimeOffset fromUtc)
        {
            if (!TryValidate(trigger, out _))
            {
                return null;
            }

            switch (trigger.Kind)
            {
                case ScheduleTriggerKind.Interval:
                    return fromUtc.AddMinutes(trigger.IntervalMinutes);

                case ScheduleTriggerKind.Daily:
                    return NextAtTime(trigger.Hour, trigger.Minute, fromUtc, _ => true);

                case ScheduleTriggerKind.Weekly:
                    return NextAtTime(
                        trigger.Hour,
                        trigger.Minute,
                        fromUtc,
                        candidate => Array.IndexOf(trigger.DaysOfWeek, candidate.DayOfWeek) >= 0);

                case ScheduleTriggerKind.Cron:
                    return NextCron(trigger.Cron, fromUtc);

                default:
                    return null;
            }
        }

        public static bool TryValidate(ScheduleTrigger trigger, out string error)
        {
            error = null;

            if (trigger == null)
            {
                error = "триггер не задан";
                return false;
            }

            switch (trigger.Kind)
            {
                case ScheduleTriggerKind.Interval:
                    if (trigger.IntervalMinutes <= 0)
                    {
                        error = "интервал повтора должен быть больше нуля";
                        return false;
                    }

                    return true;

                case ScheduleTriggerKind.Daily:
                    return ValidateTime(trigger, out error);

                case ScheduleTriggerKind.Weekly:
                    if (!ValidateTime(trigger, out error))
                    {
                        return false;
                    }

                    if (trigger.DaysOfWeek == null || trigger.DaysOfWeek.Length == 0)
                    {
                        error = "для недельного повтора нужно выбрать хотя бы один день";
                        return false;
                    }

                    return true;

                case ScheduleTriggerKind.Cron:
                    if (string.IsNullOrWhiteSpace(trigger.Cron))
                    {
                        error = "cron-выражение не задано";
                        return false;
                    }

                    return TryParseCron(trigger.Cron, out _, out error);

                default:
                    error = "неизвестный тип повтора";
                    return false;
            }
        }

        private static bool ValidateTime(ScheduleTrigger trigger, out string error)
        {
            if (trigger.Hour < 0 || trigger.Hour > 23)
            {
                error = "час должен быть в диапазоне 0..23";
                return false;
            }

            if (trigger.Minute < 0 || trigger.Minute > 59)
            {
                error = "минута должна быть в диапазоне 0..59";
                return false;
            }

            error = null;
            return true;
        }

        private static DateTimeOffset? NextAtTime(
            int hour,
            int minute,
            DateTimeOffset fromUtc,
            Func<DateTimeOffset, bool> dayMatches)
        {
            for (int offset = 0; offset <= 7; offset++)
            {
                DateTimeOffset candidate = new DateTimeOffset(
                    fromUtc.Year,
                    fromUtc.Month,
                    fromUtc.Day,
                    hour,
                    minute,
                    0,
                    fromUtc.Offset).AddDays(offset);

                if (candidate > fromUtc && dayMatches(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static DateTimeOffset? NextCron(string cron, DateTimeOffset fromUtc)
        {
            if (!TryParseCron(cron, out CronFields fields, out _))
            {
                return null;
            }

            DateTimeOffset candidate = new DateTimeOffset(
                fromUtc.Year,
                fromUtc.Month,
                fromUtc.Day,
                fromUtc.Hour,
                fromUtc.Minute,
                0,
                fromUtc.Offset);

            if (candidate <= fromUtc)
            {
                candidate = candidate.AddMinutes(1);
            }

            DateTimeOffset limit = candidate.AddYears(4);

            while (candidate <= limit)
            {
                if (fields.Matches(candidate))
                {
                    return candidate;
                }

                candidate = candidate.AddMinutes(1);
            }

            return null;
        }

        private static bool TryParseCron(string cron, out CronFields fields, out string error)
        {
            fields = null;
            error = null;

            string[] parts = cron.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length != 5)
            {
                error = "cron-выражение должно состоять из 5 полей";
                return false;
            }

            if (!TryParseField(parts[0], 0, 59, "минуты", out HashSet<int> minutes, out error)
                || !TryParseField(parts[1], 0, 23, "часы", out HashSet<int> hours, out error)
                || !TryParseField(parts[2], 1, 31, "день месяца", out HashSet<int> days, out error)
                || !TryParseField(parts[3], 1, 12, "месяц", out HashSet<int> months, out error)
                || !TryParseField(parts[4], 0, 7, "день недели", out HashSet<int> weekdays, out error))
            {
                return false;
            }

            // В cron день недели 0 и 7 — воскресенье.
            if (weekdays.Contains(7))
            {
                weekdays.Remove(7);
                weekdays.Add(0);
            }

            fields = new CronFields(minutes, hours, days, months, weekdays);
            return true;
        }

        private static bool TryParseField(
            string field,
            int min,
            int max,
            string fieldName,
            out HashSet<int> values,
            out string error)
        {
            values = new HashSet<int>();
            error = null;

            string[] parts = field.Split(',');

            foreach (string raw in parts)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    error = "поле «" + fieldName + "» содержит пустой элемент";
                    return false;
                }

                string token = raw.Trim();
                int step = 1;
                string range = token;
                int slashIndex = token.IndexOf('/');

                if (slashIndex >= 0)
                {
                    range = token.Substring(0, slashIndex);

                    if (!int.TryParse(token.Substring(slashIndex + 1), out step) || step <= 0)
                    {
                        error = "шаг в поле «" + fieldName + "» должен быть положительным числом";
                        return false;
                    }
                }

                int start;
                int end;

                if (range == "*")
                {
                    start = min;
                    end = max;
                }
                else if (range.IndexOf('-') >= 0)
                {
                    string[] bounds = range.Split('-');

                    if (bounds.Length != 2
                        || !int.TryParse(bounds[0], out start)
                        || !int.TryParse(bounds[1], out end))
                    {
                        error = "диапазон в поле «" + fieldName + "» не разобран";
                        return false;
                    }
                }
                else
                {
                    if (!int.TryParse(range, out start))
                    {
                        error = "значение в поле «" + fieldName + "» не разобрано";
                        return false;
                    }

                    end = slashIndex >= 0 ? max : start;
                }

                if (start < min || end > max || start > end)
                {
                    error = "значение в поле «" + fieldName + "» вне допустимого диапазона";
                    return false;
                }

                for (int value = start; value <= end; value += step)
                {
                    values.Add(value);
                }
            }

            if (values.Count == 0)
            {
                error = "поле «" + fieldName + "» не содержит значений";
                return false;
            }

            return true;
        }

        private sealed class CronFields
        {
            private readonly HashSet<int> _minutes;
            private readonly HashSet<int> _hours;
            private readonly HashSet<int> _days;
            private readonly HashSet<int> _months;
            private readonly HashSet<int> _weekdays;

            public CronFields(
                HashSet<int> minutes,
                HashSet<int> hours,
                HashSet<int> days,
                HashSet<int> months,
                HashSet<int> weekdays)
            {
                _minutes = minutes;
                _hours = hours;
                _days = days;
                _months = months;
                _weekdays = weekdays;
            }

            public bool Matches(DateTimeOffset value)
            {
                return _minutes.Contains(value.Minute)
                    && _hours.Contains(value.Hour)
                    && _days.Contains(value.Day)
                    && _months.Contains(value.Month)
                    && _weekdays.Contains((int)value.DayOfWeek);
            }
        }
    }
}
