using System;
using System.Collections.Generic;
using System.Globalization;
using WOTBO.App.Logging;

namespace WOTBO.Services.Logging
{
    /// <summary>
    /// Разбирает строки wotbo.log в записи. Формат:
    /// <c>yyyy-MM-dd HH:mm:ss.ffff - [LEVEL] [Category] message</c>.
    /// Строки с тем же временем, уровнем и категорией, а также строки без
    /// префикса считаются продолжением предыдущей записи.
    /// </summary>
    public sealed class LogStore
    {
        private static readonly string[] TimestampFormats =
        {
            "yyyy-MM-dd HH:mm:ss.ffff",
            "yyyy-MM-dd HH:mm:ss.fff",
            "yyyy-MM-dd HH:mm:ss.ff",
            "yyyy-MM-dd HH:mm:ss.f",
            "yyyy-MM-dd HH:mm:ss",
        };

        private readonly List<LogEntry> _entries = new List<LogEntry>();
        private long _nextSequence = 1;

        public IReadOnlyList<LogEntry> Entries
        {
            get { return _entries; }
        }

        public void Clear()
        {
            _entries.Clear();
            _nextSequence = 1;
        }

        /// <summary>
        /// Добавить одну строку. Возвращает true, если появилась новая запись;
        /// <paramref name="lastChanged"/> — если изменилась последняя запись
        /// (приклеилось продолжение).
        /// </summary>
        public bool AppendLine(string line, List<LogEntry> added, ref bool lastChanged)
        {
            if (line == null)
            {
                return false;
            }

            if (line.Length > 0 && line[0] == '\uFEFF')
            {
                line = line.Substring(1);
            }

            if (line.Length == 0)
            {
                return false;
            }

            ParsedLine parsed;
            if (TryParseLine(line, out parsed))
            {
                LogEntry last = _entries.Count > 0 ? _entries[_entries.Count - 1] : null;
                if (parsed.Level.HasValue && last != null && SameRecordHead(last, parsed))
                {
                    _entries[_entries.Count - 1] = last.AppendContinuation(line, parsed.Message);
                    lastChanged = true;
                    return false;
                }

                var entry = new LogEntry(
                    _nextSequence++,
                    parsed.Timestamp,
                    parsed.Level,
                    parsed.Category,
                    parsed.Message,
                    line);
                _entries.Add(entry);
                if (added != null) added.Add(entry);
                return true;
            }

            // Строка без временного префикса — продолжение предыдущей записи
            // (например, стек без префикса или старый формат).
            if (_entries.Count > 0)
            {
                LogEntry last = _entries[_entries.Count - 1];
                _entries[_entries.Count - 1] = last.AppendContinuation(line, line);
                lastChanged = true;
                return false;
            }

            var orphan = new LogEntry(_nextSequence++, null, null, string.Empty, line, line);
            _entries.Add(orphan);
            if (added != null) added.Add(orphan);
            return true;
        }

        private static bool SameRecordHead(LogEntry last, ParsedLine parsed)
        {
            return last.Level.HasValue
                && last.Level.Value == parsed.Level.Value
                && Nullable.Equals(last.Timestamp, parsed.Timestamp)
                && string.Equals(last.Category, parsed.Category, StringComparison.Ordinal);
        }

        private static bool TryParseLine(string line, out ParsedLine parsed)
        {
            parsed = default(ParsedLine);

            int separator = line.IndexOf(" - ", StringComparison.Ordinal);
            if (separator < 19 || separator > 24)
            {
                return false;
            }

            DateTime timestamp;
            if (!DateTime.TryParseExact(
                line.Substring(0, separator),
                TimestampFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out timestamp))
            {
                return false;
            }

            string rest = line.Substring(separator + 3);
            LogLevel? level = null;
            string category = string.Empty;
            string message = rest;

            if (rest.Length > 0 && rest[0] == '[')
            {
                int levelEnd = rest.IndexOf(']');
                if (levelEnd > 1)
                {
                    LogLevel parsedLevel;
                    if (TryParseLevel(rest.Substring(1, levelEnd - 1), out parsedLevel))
                    {
                        level = parsedLevel;
                        string afterLevel = rest.Substring(levelEnd + 1).TrimStart(' ');
                        category = string.Empty;

                        if (afterLevel.Length > 0 && afterLevel[0] == '[')
                        {
                            int categoryEnd = afterLevel.IndexOf(']');
                            if (categoryEnd > 0)
                            {
                                category = afterLevel.Substring(1, categoryEnd - 1);
                                afterLevel = afterLevel.Substring(categoryEnd + 1);
                            }
                        }

                        if (afterLevel.Length > 0 && afterLevel[0] == ' ')
                        {
                            afterLevel = afterLevel.Substring(1);
                        }

                        message = afterLevel;
                    }
                }
            }

            parsed = new ParsedLine
            {
                Timestamp = timestamp,
                Level = level,
                Category = category,
                Message = message,
            };
            return true;
        }

        private static bool TryParseLevel(string token, out LogLevel level)
        {
            switch ((token ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "TRACE":
                    level = LogLevel.Trace;
                    return true;
                case "DEBUG":
                    level = LogLevel.Debug;
                    return true;
                case "INFO":
                    level = LogLevel.Info;
                    return true;
                case "WARN":
                case "WARNING":
                    level = LogLevel.Warn;
                    return true;
                case "ERROR":
                    level = LogLevel.Error;
                    return true;
                default:
                    level = LogLevel.Info;
                    return false;
            }
        }

        private struct ParsedLine
        {
            public DateTime Timestamp;
            public LogLevel? Level;
            public string Category;
            public string Message;
        }
    }
}
