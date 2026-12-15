using System;
using System.Collections.Generic;
using WOTBO.App.Logging;

namespace WOTBO.Services.Logging
{
    [Flags]
    public enum LogLevelFilter
    {
        None = 0,
        Error = 1,
        Warn = 2,
        Info = 4,
        Debug = 8,
        Trace = 16,
        All = Error | Warn | Info | Debug | Trace,
    }

    public sealed class LogLevelCounts
    {
        public int Total { get; internal set; }
        public int Error { get; internal set; }
        public int Warn { get; internal set; }
        public int Info { get; internal set; }
        public int Debug { get; internal set; }
        public int Trace { get; internal set; }

        public void Add(LogEntry entry)
        {
            if (entry == null) return;

            Total++;
            switch (entry.EffectiveLevel)
            {
                case LogLevel.Error: Error++; break;
                case LogLevel.Warn: Warn++; break;
                case LogLevel.Info: Info++; break;
                case LogLevel.Debug: Debug++; break;
                case LogLevel.Trace: Trace++; break;
            }
        }
    }

    /// <summary>Фильтр по уровню и поиск по категории/сообщению.</summary>
    public static class LogFilter
    {
        /// <summary>Набор уровней, выбранный в окне журнала при открытии.</summary>
        public const LogLevelFilter DefaultLevels =
            LogLevelFilter.Error | LogLevelFilter.Warn | LogLevelFilter.Info;

        public static LogLevelFilter ForLevel(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Error: return LogLevelFilter.Error;
                case LogLevel.Warn: return LogLevelFilter.Warn;
                case LogLevel.Info: return LogLevelFilter.Info;
                case LogLevel.Debug: return LogLevelFilter.Debug;
                case LogLevel.Trace: return LogLevelFilter.Trace;
                default: return LogLevelFilter.Info;
            }
        }

        public static bool Matches(LogEntry entry, LogLevelFilter levels, string search)
        {
            if (entry == null)
            {
                return false;
            }

            LogLevelFilter mask = levels == LogLevelFilter.None ? LogLevelFilter.All : levels;
            if ((mask & ForLevel(entry.EffectiveLevel)) == 0)
            {
                return false;
            }

            return MatchesSearch(entry, search);
        }

        public static LogLevelCounts Count(IReadOnlyList<LogEntry> entries, string search)
        {
            var counts = new LogLevelCounts();
            if (entries == null)
            {
                return counts;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                LogEntry entry = entries[i];
                if (!MatchesSearch(entry, search))
                {
                    continue;
                }

                counts.Add(entry);
            }

            return counts;
        }

        public static List<LogRow> BuildRows(
            IReadOnlyList<LogEntry> entries,
            LogLevelFilter levels,
            string search)
        {
            var rows = new List<LogRow>();
            if (entries == null)
            {
                return rows;
            }

            DateTime? lastDate = null;
            for (int i = 0; i < entries.Count; i++)
            {
                LogEntry entry = entries[i];
                if (!Matches(entry, levels, search))
                {
                    continue;
                }

                if (entry.Timestamp.HasValue)
                {
                    DateTime date = entry.Timestamp.Value.Date;
                    if (!lastDate.HasValue || lastDate.Value != date)
                    {
                        rows.Add(LogRow.Header(date));
                        lastDate = date;
                    }
                }

                rows.Add(LogRow.ForEntry(entry));
            }

            return rows;
        }

        private static bool MatchesSearch(LogEntry entry, string search)
        {
            string query = (search ?? string.Empty).Trim();
            if (query.Length == 0)
            {
                return true;
            }

            return IndexOf(entry.Message, query) >= 0
                || IndexOf(entry.Category, query) >= 0;
        }

        private static int IndexOf(string text, string query)
        {
            return string.IsNullOrEmpty(text)
                ? -1
                : text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        }
    }
}
